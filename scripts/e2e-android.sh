#!/usr/bin/env bash
#
# Android device smoke E2E for the Omnia clipboard client.
#
# Requires:
#   * a booted emulator or physical device visible to adb
#   * the Omnia API listening on the host at http://127.0.0.1:8080 (default) and /ready returning 200
#   * artifacts/omnia-android-1.0.0.apk (or APK=<path>)
#
# The shipped APK talks to http://localhost:8080, so adb reverse maps the device loopback to the
# host. No emulator => the script prints SKIP and exits 0 unless E2E_REQUIRE_DEVICE=1.
#
# UI automation notes:
#   * Avalonia renders into a single Android surface and publishes its AutomationProperties.Name
#     values (and TextBox placeholders) through the accessibility bridge, so every interaction is
#     resolved from a uiautomator dump by text/content-desc.
#   * There are no coordinate fallbacks: a target the accessibility tree does not expose fails the
#     run instead of tapping a guessed point, because a wrong tap still lets the run continue and
#     can produce a false pass.
#   * Artifacts: artifacts/android/e2e.png and artifacts/android/e2e-logcat.txt on failure.

set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
APK="${APK:-$ROOT/artifacts/omnia-android-1.0.0.apk}"
PACKAGE="${PACKAGE:-com.welazure.omnia}"
API_PORT="${API_PORT:-8080}"
API_URL="${API_URL:-http://127.0.0.1:$API_PORT}"
ARTIFACT_DIR="${ARTIFACT_DIR:-$ROOT/artifacts/android}"
REQUIRE_DEVICE="${E2E_REQUIRE_DEVICE:-0}"
EMAIL="e2e-android-$(date +%s)-$RANDOM@example.com"
PASSWORD="E2e-Passw0rd!$RANDOM"
CLIP="android-e2e-$RANDOM$RANDOM"

log()  { printf '%s\n' "$*"; }
fail() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }
skip() { printf 'SKIP: %s\n' "$*" >&2; exit 0; }

find_adb() {
  if [[ -n "${ADB:-}" ]]; then printf '%s' "$ADB"; return; fi
  if command -v adb >/dev/null 2>&1; then command -v adb; return; fi
  local candidate
  for candidate in \
    "${ANDROID_HOME:-}/platform-tools/adb" \
    "${ANDROID_SDK_ROOT:-}/platform-tools/adb" \
    "${HOME:-}/Android/Sdk/platform-tools/adb" \
    "${HOME:-}/Library/Android/sdk/platform-tools/adb" \
    "C:/Android/sdk/platform-tools/adb.exe"; do
    if [[ -n "$candidate" && -x "$candidate" ]]; then printf '%s' "$candidate"; return; fi
  done
  return 1
}

ADB_BIN="$(find_adb)" || skip "adb was not found. Set ADB=/path/to/adb or ANDROID_HOME."

if ! "$ADB_BIN" get-state >/dev/null 2>&1; then
  if [[ "$REQUIRE_DEVICE" == "1" ]]; then
    fail "no booted Android device/emulator is attached (adb devices)."
  fi
  skip "no booted Android device/emulator is attached. Start one (emulator -avd <name>) and rerun."
fi

SERIAL="${ANDROID_SERIAL:-$("$ADB_BIN" devices | awk 'NR>1 && $2=="device" {print $1; exit}')}"
[[ -n "$SERIAL" ]] || skip "adb reports no device in the 'device' state."
ADB_CMD=("$ADB_BIN" -s "$SERIAL")

[[ -f "$APK" ]] || fail "APK not found: $APK (set APK=<path>)."

log "==> Device: $SERIAL"
log "==> Checking API at $API_URL/ready"
if ! curl -fsS --max-time 5 "$API_URL/ready" >/dev/null 2>&1; then
  fail "the API is not ready at $API_URL/ready. Start it (docker compose up -d) before running the Android E2E."
fi

if [[ "$API_PORT" != "8080" ]]; then
  log "WARNING: the shipped APK targets http://localhost:8080; API_PORT=$API_PORT is only useful for a custom build."
fi

mkdir -p "$ARTIFACT_DIR"

capture_failure() {
  local code=$?
  if [[ $code -ne 0 ]]; then
    log "==> Capturing failure artifacts"
    "$ADB_CMD" exec-out screencap -p > "$ARTIFACT_DIR/e2e.png" 2>/dev/null || true
    "$ADB_CMD" logcat -d > "$ARTIFACT_DIR/e2e-logcat.txt" 2>/dev/null || true
    "$ADB_CMD" shell uiautomator dump /sdcard/omnia-e2e.xml >/dev/null 2>&1 || true
    "$ADB_CMD" shell cat /sdcard/omnia-e2e.xml > "$ARTIFACT_DIR/e2e-ui.xml" 2>/dev/null || true
    log "    $ARTIFACT_DIR/e2e.png"
    log "    $ARTIFACT_DIR/e2e-logcat.txt"
  fi
}
trap capture_failure EXIT

log "==> Installing $APK"
"$ADB_CMD" install -r "$APK" >/dev/null

log "==> Mapping device tcp:$API_PORT -> host tcp:$API_PORT"
"$ADB_CMD" reverse "tcp:$API_PORT" "tcp:$API_PORT" >/dev/null

# Fresh install state keeps the login flow deterministic across reruns.
"$ADB_CMD" shell pm clear "$PACKAGE" >/dev/null 2>&1 || true
"$ADB_CMD" shell am force-stop "$PACKAGE" >/dev/null 2>&1 || true
"$ADB_CMD" logcat -c >/dev/null 2>&1 || true

# First-boot OOBE screens can steal focus on a fresh emulator. The Google APIs image ships
# Calendar with a multi-page "What's New" flow that re-opens even after force-stop, so disable it.
"$ADB_CMD" shell pm disable-user --user 0 com.google.android.calendar >/dev/null 2>&1 || true
for system_pkg in com.google.android.calendar com.google.android.apps.photos com.android.vending; do
  "$ADB_CMD" shell am force-stop "$system_pkg" >/dev/null 2>&1 || true
done
"$ADB_CMD" shell input keyevent 82 >/dev/null 2>&1 || true
"$ADB_CMD" shell wm dismiss-keyguard >/dev/null 2>&1 || true

MAIN_COMPONENT="$("$ADB_CMD" shell cmd package resolve-activity --brief "$PACKAGE" 2>/dev/null | tail -1 | tr -d '\r')"

is_foreground() {
  "$ADB_CMD" shell dumpsys window 2>/dev/null | grep -E 'mCurrentFocus|mFocusedApp' | grep -q "$PACKAGE"
}

bring_to_front() {
  if [[ "$MAIN_COMPONENT" == */* ]]; then
    "$ADB_CMD" shell am start -n "$MAIN_COMPONENT" >/dev/null 2>&1 || true
  else
    "$ADB_CMD" shell monkey -p "$PACKAGE" -c android.intent.category.LAUNCHER 1 >/dev/null 2>&1 || true
  fi
}

wait_for_foreground() {
  local deadline=$((SECONDS + 180))
  while (( SECONDS < deadline )); do
    if is_foreground; then
      return 0
    fi
    sleep 1
  done
  return 1
}

ensure_foreground() {
  if is_foreground; then
    return 0
  fi

  bring_to_front
  local deadline=$((SECONDS + 30))
  while (( SECONDS < deadline )); do
    if is_foreground; then
      return 0
    fi
    sleep 1
  done
  return 1
}

log "==> Launching $PACKAGE"
bring_to_front
wait_for_foreground || fail "$PACKAGE did not come to the foreground within 180s."

# Let Avalonia lay out the first frame.
sleep 3

dump_ui() {
  # A failed dump leaves the previous file in place; deleting it first keeps stale nodes from
  # looking like the current screen.
  "$ADB_CMD" shell rm -f /sdcard/omnia-e2e.xml >/dev/null 2>&1 || true
  "$ADB_CMD" shell uiautomator dump /sdcard/omnia-e2e.xml >/dev/null 2>&1 || return 1
  local xml
  xml="$("$ADB_CMD" shell cat /sdcard/omnia-e2e.xml 2>/dev/null)" || return 1
  [[ "$xml" == *"<hierarchy"* ]] || return 1
  printf '%s' "$xml"
}

# Prints "x y" (pixel center) of the first node whose text or content-desc contains the needle.
# Only those two attributes are searched: resource-id/class names must never satisfy a lookup.
find_node_center() {
  local needle=$1
  local xml
  xml="$(dump_ui)" || return 1
  printf '%s' "$xml" | sed 's/></>\n</g' | awk -v needle="$needle" '
    {
      text = ""; desc = ""
      if (match($0, /text="[^"]*"/)) text = substr($0, RSTART + 6, RLENGTH - 7)
      if (match($0, /content-desc="[^"]*"/)) desc = substr($0, RSTART + 14, RLENGTH - 15)
      if (index(text, needle) == 0 && index(desc, needle) == 0) next
      if (match($0, /bounds="\[[0-9]+,[0-9]+\]\[[0-9]+,[0-9]+\]"/)) {
        b = substr($0, RSTART + 8, RLENGTH - 9)
        gsub(/\]\[/, ",", b)
        gsub(/[\[\]"]/, "", b)
        n = split(b, p, ",")
        if (n == 4) {
          printf "%d %d\n", (p[1] + p[3]) / 2, (p[2] + p[4]) / 2
          exit
        }
      }
    }'
}

# Prints the first needle that appears in a node's text or content-desc, from a single dump.
ui_contains() {
  local xml needle
  xml="$(dump_ui)" || return 1
  for needle in "$@"; do
    if printf '%s' "$xml" | sed 's/></>\n</g' \
        | grep -oE '(text|content-desc)="[^"]*"' | grep -Fq -- "$needle"; then
      printf '%s' "$needle"
      return 0
    fi
  done
  return 1
}

# Taps the first node matching one of the needles. A missing target is fatal: tapping a guessed
# coordinate can hit the wrong control and still let the run continue into a false pass.
tap_node() {
  local label=$1
  shift
  local needle center
  for needle in "$@"; do
    center="$(find_node_center "$needle" || true)"
    if [[ -n "$center" ]]; then
      log "    tap '$needle' at $center (uiautomator)"
      # shellcheck disable=SC2086
      "$ADB_CMD" shell input tap $center
      return 0
    fi
  done
  fail "uiautomator did not expose $label (tried: $*); refusing to tap a guessed coordinate."
}

# The accessibility tree is the only supported interaction path, so wait for it to publish the
# login form rather than proceeding with blind taps.
wait_for_login() {
  local deadline=$((SECONDS + 60))
  while (( SECONDS < deadline )); do
    if find_node_center "Sign in or sign up" >/dev/null 2>&1; then
      return 0
    fi
    ensure_foreground || true
    sleep 1
  done
  return 1
}

wait_for_login || fail "the login form was not exposed through uiautomator (check $ARTIFACT_DIR)."
log "==> Login UI detected through uiautomator."

log "==> Switching to registration mode"
tap_node "the sign-in/sign-up toggle" "Switch between sign in and sign up"
sleep 1

log "==> Filling credentials for $EMAIL"
tap_node "the email field" "Email"
"$ADB_CMD" shell input text "${EMAIL// /%s}"
tap_node "the password field" "Password"
"$ADB_CMD" shell input text "${PASSWORD// /%s}"

log "==> Registering"
tap_node "the submit button" "Sign in or sign up"

# Login failures render as an inline message above the submit button; detecting them fails fast
# instead of burning the workspace timeout.
login_error() {
  ui_contains "Invalid email or password." "That email is already registered." \
              "Too many sign-in attempts" "Session expired"
}

# Wait for the workspace itself. The API login is a secondary confirmation only: the clip step
# needs the real workspace on screen, and a first-boot OOBE app can steal focus mid-flow.
wait_for_workspace() {
  local deadline=$((SECONDS + 90))
  local error
  while (( SECONDS < deadline )); do
    if ui_contains "New clip" "Send clip" "Auto-sync clipboard" "Open account" "No clips yet" \
        >/dev/null; then
      return 0
    fi
    if error="$(login_error)"; then
      fail "registration failed: '$error' (check $ARTIFACT_DIR)."
    fi
    ensure_foreground || true
    sleep 2
  done
  return 1
}

wait_for_workspace || fail "registration did not reach the workspace (check $ARTIFACT_DIR)."

log "==> Creating a clip"
ensure_foreground || true
tap_node "the clip input" "New clip" "Type a clip"
"$ADB_CMD" shell input text "${CLIP// /%s}"
"$ADB_CMD" shell input keyevent 66   # KEYCODE_ENTER
sleep 3

if ui_contains "$CLIP" >/dev/null; then
  log "==> Clip '$CLIP' is visible in the UI (uiautomator)."
else
  log "WARNING: uiautomator did not expose the clip text (Avalonia renders into one surface)."
  log "         Verifying the clip through the API instead; inspect $ARTIFACT_DIR/e2e.png."
  TOKEN="$(curl -fsS --max-time 5 -H 'Content-Type: application/json' \
      -d "{\"email\":\"$EMAIL\",\"password\":\"$PASSWORD\"}" "$API_URL/auth/login" \
      | sed -n 's/.*"token":"\([^"]*\)".*/\1/p')"
  [[ -n "$TOKEN" ]] || fail "could not obtain an API token for $EMAIL."
  curl -fsS --max-time 5 -H "Authorization: Bearer $TOKEN" "$API_URL/clips?limit=50" \
    | grep -q "$CLIP" || fail "clip '$CLIP' was not found through the API."
  log "==> Clip '$CLIP' exists on the server."
fi

"$ADB_CMD" exec-out screencap -p > "$ARTIFACT_DIR/e2e.png"
log "==> Screenshot: $ARTIFACT_DIR/e2e.png"
log "PASS: Android smoke E2E completed."
