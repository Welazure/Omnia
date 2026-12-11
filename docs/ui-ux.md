# UI/UX design notes

Omnia is a single-purpose utility: move a short clip between devices. The UI is a calm, dark,
mobile-first surface with one primary action per screen and no decorative chrome.

## Design tokens

Defined once in `src/Omnia.Client/App.axaml` and referenced by every view.

| Token | Value | Use |
|---|---|---|
| `OmniaBackgroundColor` | `#0B0B10` | App and window background |
| `OmniaSurfaceColor` | `#15151D` | Cards, composer |
| `OmniaSurfaceAltColor` | `#1D1D28` | Inputs, hover state |
| `OmniaBorderColor` | `#2A2A38` | Card and input borders |
| `OmniaForegroundColor` | `#F5F5F7` | Primary text |
| `OmniaMutedColor` | `#9A9AA8` | Captions, secondary text |
| `OmniaAccentColor` | `#6C8CFF` | Primary button, focus, selection |
| `OmniaDangerColor` | `#FF6B6B` | Errors, destructive action |
| `OmniaSuccessColor` | `#4CD07D` | Connected state |
| `OmniaWarningColor` | `#F5A524` | Reconnecting state |

Spacing uses a 4/8/12/16/20/24 scale. Cards use a 16px radius, inputs and buttons 12px, pills 20px.

## Typography

- Title: 24–28px, bold.
- Body: 15px, line height 22px for clip content.
- Caption: 12px, muted.
- The app uses the bundled Inter font (`WithInterFont`).

## Interaction model

- **Send**: type in the composer and press Enter or tap **Send**. Empty input is rejected with an
  inline message.
- **Copy**: tap a clip card. On Android/Desktop this writes the OS clipboard; the browser requires a
  secure context (HTTPS) for the Clipboard API.
- **Delete**: swipe a clip card left past 60px. A red underlay is revealed during the swipe.
- **Auto-sync**: the `Clipboard sync` card explains the current state (`Auto-sync on`,
  `Auto-sync on - offline`, `Auto-sync off`) and pauses both directions when off.
- **Navigate**: **Account → Back to clips** returns to the workspace without signing out; the Android
  system back button does the same from the account page.
- **Recovery**: a `Live` / `Reconnecting` pill shows the hub state; a failed load shows a retry card;
  transient failures appear as a top notification with a retry action.

## Accessibility

- All interactive controls keep their `AutomationProperties.Name` values, which the desktop and
  Android E2E suites use.
- Text contrast: `#F5F5F7` on `#0B0B10` ≈ 18:1; muted `#9A9AA8` ≈ 7:1; accent on background ≈ 6:1.
- Primary buttons and inputs are at least 46px high; ghost buttons 44px.
- The focused input gets an accent border; buttons keep the Fluent focus adorner.
- Icons are vector `Path` geometry, not emoji.
- Color is never the only signal: the connection pill includes a text label, and errors include text.

## Responsive layout

- Workspace: 20px side margins, content capped at 760px and centered.
- Login/Account: a single card capped at 360px, stretched to the available width on small phones.
- The list scrolls independently; the composer and sync card stay above it.
- Android uses a dark splash (`#0B0B10`) and dark status/navigation bars.

## Screenshots

| Screen | Image |
|---|---|
| Login (deployed web) | [deployed-login.png](screenshots/deployed-login.png) |
| Workspace, empty (deployed web) | [deployed-workspace.png](screenshots/deployed-workspace.png) |
| Workspace with a clip (deployed web) | [deployed-clip.png](screenshots/deployed-clip.png) |
| Android workspace after the smoke E2E | [android-e2e.png](screenshots/android-e2e.png) |

## Known limitations

- Dark theme only; there is no light variant.
- The browser clipboard needs a secure context; the private HTTP deployment cannot use it.
- There are no animations beyond progress indicators; the swipe has no spring/transition.
