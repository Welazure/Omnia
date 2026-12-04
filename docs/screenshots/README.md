# Screenshots

Rendered from the real Avalonia views on the headless platform at 480×720 (a typical phone
viewport), using stub services so the images show UI state only.

| File | State |
| --- | --- |
| `login.png` | Sign-in form, initial state: empty fields, no error, submit enabled. |
| `workspace-empty.png` | Clipboard workspace after the first load with no clips: the empty-state panel replaces a blank list. |
| `workspace-clips.png` | Clipboard workspace in the success state with three clips from different devices. |
| `error-retry.png` | Clipboard workspace after the first load failed: visible error message and a Retry button. |

The startup spinner (`Connecting…`), per-form loading indicators, field validation messages and the
copy/remote-clip toasts are exercised by `tests/Omnia.Client.Tests`; they are transient states and
are not captured here.
