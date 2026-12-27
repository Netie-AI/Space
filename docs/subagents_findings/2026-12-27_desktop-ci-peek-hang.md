# Desktop CI hang and dead runner on PR #356

**Expected:** the desktop job drives the peek and reports pass or fail.
**Actual:** it hung right after the first PDF peek, then the runner died with no log or artifact.

**Causes (found one at a time, each shown by a later run):**
1. `PreviewWebView.Focus()` from code blocked the UI thread (stack dump; no hang once removed).
2. The test sent Ctrl+C to whatever window was in front, including the runner console (log: "foreground is WindowsTerminal").
3. Focus-Window tapped Alt on the front window, which likely opened menu mode and ate the next keys (inferred; fixed by removing the tap).
4. Real app bugs behind them: WPF PageDown is named "Next"; PDF text had `user-select: none`; the Ctrl+C forwarder blocked the page's own copy.

**Class:** a test that drives a desktop by global input without proving its target. Also, lane code merged without ever running the real-window job.
**Invariant:** assert the artifact the user receives; silent fallback is a lie.
**Repro:** check out `3f9b80c` and run the Desktop workflow.
