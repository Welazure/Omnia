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
#   * Avalonia renders into a single Android surface, so text nodes are only visible through its
#     accessibility bridge. The script prefers uiautomator bounds when the node text is exposed and
#     falls back to deterministic DIP coordinates derived from the login/workspace layouts.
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

screen_size() {
  "$ADB_CMD" shell wm size | awk -F': ' '/Physical|Override/ {value=$2} END {print value}'
}

density() {
  "$ADB_CMD" shell wm density | awk -F': ' '/Physical|Override/ {value=$2} END {print value}'
}

SIZE="$(screen_size)"
W="${SIZE%x*}"
H="${SIZE#*x}"
[[ -n "$W" && -n "$H" ]] || fail "could not read the device screen size (wm size)."

DENSITY="$(density)"
DENSITY="${DENSITY:-420}"

# LoginView (adaptive layout): title, subtitle, email, password, optional inline error text,
# submit, optional "Try again", then the sign-in/sign-up toggle. Spacing is 12 DIP and the panel is
# centered vertically inside the Avalonia surface, which excludes the status/navigation bars.
# The accessibility tree is authoritative; these offsets are only the last-resort fallback.
PANEL_DIP=248
EMAIL_OFFSET_DIP=97
PASSWORD_OFFSET_DIP=143
SUBMIT_OFFSET_DIP=187
TOGGLE_OFFSET_DIP=231

# Bounds of the app window (the Avalonia surface): "[l,t][r,b]" on the Frame line.
app_frame() {
  "$ADB_CMD" shell dumpsys window windows 2>/dev/null | awk -v pkg="$PACKAGE" '
    /Window\{/ { is_app = index($0, pkg) > 0; next }
    is_app && /frame=\[/ {
      if (match($0, /frame=\[[0-9]+,[0-9]+\]\[[0-9]+,[0-9]+\]/)) {
        b = substr($0, RSTART + 6, RLENGTH - 6)
        gsub(/[\[\]]/, " ", b)
        print b
        exit
      }
    }'
}

read -r FRAME_LEFT FRAME_TOP FRAME_RIGHT FRAME_BOTTOM < <(app_frame) || true
FRAME_LEFT="${FRAME_LEFT:-0}"
FRAME_TOP="${FRAME_TOP:-0}"
FRAME_RIGHT="${FRAME_RIGHT:-$W}"
FRAME_BOTTOM="${FRAME_BOTTOM:-$H}"

PANEL_PX=$(( PANEL_DIP * DENSITY / 160 ))
TOP_PX=$(( (FRAME_TOP + FRAME_BOTTOM) / 2 - PANEL_PX / 2 ))
EMAIL_Y_PX=$(( TOP_PX + EMAIL_OFFSET_DIP * DENSITY / 160 ))
PASSWORD_Y_PX=$(( TOP_PX + PASSWORD_OFFSET_DIP * DENSITY / 160 ))
SUBMIT_Y_PX=$(( TOP_PX + SUBMIT_OFFSET_DIP * DENSITY / 160 ))
TOGGLE_Y_PX=$(( TOP_PX + TOGGLE_OFFSET_DIP * DENSITY / 160 ))
X_PX=$(( (FRAME_LEFT + FRAME_RIGHT) / 2 ))

# ClipboardView: header (~52 DIP), toggle row, then ClipInput at ~110 DIP from the top.
CLIP_INPUT_Y_PX=$(( (52 + 4 + 32 + 6 + 16) * DENSITY / 160 ))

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

# Prints "x y" (pixel center) of the first node whose text/content-desc contains the needle.
find_node_center() {
  local needle=$1
  local xml
  xml="$(dump_ui)" || return 1
  printf '%s' "$xml" | sed 's/></>\n</g' | awk -v needle="$needle" '
    index($0, needle) {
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

tap_text_or_fallback() {
  local needle=$1 fallback_y=$2
  local center
  center="$(find_node_center "$needle" || true)"
  if [[ -n "$center" ]]; then
    log "    tap '$needle' at $center (uiautomator)"
    # shellcheck disable=SC2086
    "$ADB_CMD" shell input tap $center
  else
    log "    tap '$needle' at fallback y=${fallback_y}px"
    "$ADB_CMD" shell input tap "$X_PX" "$fallback_y"
  fi
}

# Best-effort confirmation that the login UI is on screen. Avalonia publishes the
# AutomationProperties.Name values as node text ("Sign in or sign up"), so the accessibility tree is
# the primary path; the layout coordinates below are only used when the bridge exposes nothing.
if find_node_center "Sign in or sign up" >/dev/null 2>&1; then
  log "==> Login UI detected through uiautomator."
else
  log "==> Login UI not exposed by uiautomator; using layout coordinates."
fi

log "==> Switching to registration mode"
tap_text_or_fallback "Switch between sign in and sign up" "$TOGGLE_Y_PX"
sleep 1

log "==> Filling credentials for $EMAIL"
tap_text_or_fallback "Email" "$EMAIL_Y_PX"
"$ADB_CMD" shell input text "${EMAIL// /%s}"
tap_text_or_fallback "Password" "$PASSWORD_Y_PX"
"$ADB_CMD" shell input text "${PASSWORD// /%s}"

log "==> Registering"
tap_text_or_fallback "Sign in or sign up" "$SUBMIT_Y_PX"

# Login failures render as an inline message above the submit button; detecting them fails fast
# instead of burning the workspace timeout.
login_error() {
  local needle
  for needle in "Invalid email or password." "That email is already registered." \
                "Too many sign-in attempts" "Session expired"; do
    if find_node_center "$needle" >/dev/null 2>&1; then
      printf '%s' "$needle"
      return 0
    fi
  done
  return 1
}

# Wait for the workspace itself. The API login is a secondary confirmation only: the clip step
# needs the real workspace on screen, and a first-boot OOBE app can steal focus mid-flow.
wait_for_workspace() {
  local deadline=$((SECONDS + 90))
  local error
  while (( SECONDS < deadline )); do
    if find_node_center "Type a clip" >/dev/null 2>&1 \
      || find_node_center "Auto-sync clipboard" >/dev/null 2>&1 \
      || find_node_center "Open account" >/dev/null 2>&1; then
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
tap_text_or_fallback "Type a clip" "$CLIP_INPUT_Y_PX"
"$ADB_CMD" shell input text "${CLIP// /%s}"
"$ADB_CMD" shell input keyevent 66   # KEYCODE_ENTER
sleep 3

UI_XML="$(dump_ui || true)"
if printf '%s' "$UI_XML" | grep -q "$CLIP"; then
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
