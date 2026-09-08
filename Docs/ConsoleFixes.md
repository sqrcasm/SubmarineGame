# Unity Console fixes

The reported errors originated in Assistant 2.19.0-pre.2 and the Multiplayer Play Mode virtual editor. The initial Console inspection covered only the main editor; Player 2 has its own log at `Library/VP/mppmbe17216f/Logs/Editor.log`.

The project now uses an embedded copy of the same Assistant version with these corrections:

- MCP startup is restricted to the main editor on Unity 6.3 and later. Virtual players cannot open its connection approval window. The main editor retains MCP, including its existing approval and validation rules.
- The Assistant relay captures the process being monitored. Delayed exit callbacks from an old process cannot fail or clean up a replacement. A zero exit code produces `Stopped`; nonzero exits remain failures.
- Windows extracts the actual Authenticode signer through its native certificate API. Unity Mono's signed-file reader rejected the Windows-verified Codex executable and sometimes exhausted memory. The existing hash calculation, chain checks, and approval policies remain in place.
- Existing upstream serialization fixes and the synchronous checkpoint handler are enabled for Unity 6.5. Generated-model importers use the supported `InPrefab` material location on Unity 6.5 and later.

The project's last two legacy cursor input reads were migrated to the Input System, and Active Input Handling is set to Input System only. The offline verification utility also uses `FindAnyObjectByType` in place of the deprecated ordered lookup.

## Reproduce on another checkout

The generated embedded package contains approximately 536 MB of upstream files and is ignored by Git. The small reviewed source overrides, original and patched hashes, and installer are kept under `Tools/UnityAssistantFixes` and `Tools/Install-UnityAssistantFixes.ps1`. The registry package cache is not edited.

After Unity has resolved the registry dependencies once, close Unity and run:

```powershell
./Tools/Install-UnityAssistantFixes.ps1
```

The installer refuses an unknown upstream version or a differing existing embedded package. Keep the embedded package while using these fixes. To return to a future upstream release, close Unity, move the generated `Packages/com.unity.ai.assistant` folder out of `Packages`, and select the upstream release through Package Manager; review whether it contains these corrections first.

## Validation

`Tools/Test-UnityAssistantFixes.ps1` compares the extracted signer with Windows Authenticode and checks an unsigned executable. It compiles the patched relay-monitoring method directly from the installed source, exercises real child-process exit events, and verifies clean exits, genuine failures, stale callbacks, and intentional shutdowns. Results are in `Docs/Verification/assistant-regression-checks.txt`.

The certificate reader was also executed inside Unity's Mono runtime successfully. The main editor's bridge remained running with the embedded package loaded. After restarting Unity, both the main and Player 2 Consoles showed **0 errors and 0 warnings**, including after entering and leaving Play Mode. The offline gameplay proof passed again in 40.87 seconds. Live Console verification is recorded in `Docs/Verification/assistant-console-verification.txt`; the new gameplay report is `Docs/Verification/offline-editor-after-console-fixes.txt`.

`NoSubscription` messages are informational notices from Unity's optional AI asset service. They represent account access, which this patch does not alter.
