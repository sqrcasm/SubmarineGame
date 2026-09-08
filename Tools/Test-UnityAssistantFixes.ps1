param(
    [Parameter(Mandatory=$true)][string]$SignedExecutable,
    [string]$UnsignedExecutable = (Join-Path (Split-Path -Parent $PSScriptRoot) 'Builds/TechnicalDive/TechnicalDive.exe')
)
$ErrorActionPreference = 'Stop'
$packageRoot = Join-Path (Split-Path -Parent $PSScriptRoot) 'Packages/com.unity.ai.assistant'
$reader = '#define UNITY_EDITOR_WIN' + "`n" + (Get-Content -LiteralPath (Join-Path $packageRoot 'Modules/Unity.AI.MCP.Editor/Security/WindowsSignerCertificate.cs') -Raw).Replace('static class WindowsSignerCertificate', 'public static class WindowsSignerCertificate')
# This harness runs on PowerShell's modern .NET; Unity Mono still requires this constructor.
Add-Type -TypeDefinition $reader -CompilerOptions '/nowarn:SYSLIB0057'
$certificate = [Unity.AI.MCP.Editor.Security.WindowsSignerCertificate]::Read($SignedExecutable)
$windowsSignature = Get-AuthenticodeSignature -LiteralPath $SignedExecutable
if (!$certificate -or $windowsSignature.Status -ne 'Valid' -or $certificate.Thumbprint -ne $windowsSignature.SignerCertificate.Thumbprint) {
    throw 'Signer extraction does not match the Windows-verified executable.'
}
$certificate.Dispose()
Write-Output 'PASS: embedded signer matches Windows Authenticode.'
if ($null -ne [Unity.AI.MCP.Editor.Security.WindowsSignerCertificate]::Read($UnsignedExecutable)) {
    throw 'Unsigned executable incorrectly identified as signed.'
}
Write-Output 'PASS: unsigned executable remains unsigned.'

# Compile the actual patched monitoring method with controllable state and a main-thread queue.
# Real child processes supply exit events; no copy of the implementation is kept in the test.
$relay = Get-Content -LiteralPath (Join-Path $packageRoot 'Editor/Assistant/Relay/RelayService.cs') -Raw
$start = $relay.IndexOf('        void SetupProcessMonitoring()')
$end = $relay.IndexOf('        void SetupClientEvents()', $start)
if ($start -lt 0 -or $end -lt 0) { throw 'Relay monitoring method not found.' }
$method = $relay.Substring($start, $end - $start)
$harness = @'
using System;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
public class RelayMonitorVerification
{
    enum RelayStatus { Running, Stopping, Stopped, Failed }
    class State { public RelayStatus Status = RelayStatus.Running; }
    static class EditorTask { public static Action delayCall; }
    Process m_ProcessHandle;
    State m_State = new State();
    int cleanups, clears;
    string error;
    void TransitionTo(RelayStatus state, string message = null) { m_State.Status = state; error = message; }
    void Cleanup() { cleanups++; m_ProcessHandle = null; }
    void ClearPersistedState() { clears++; }
    void NotifyWaitingClients(bool success, string message) { }
    __MONITORING_METHOD__
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    public static string[] Run(string commandInterpreter)
    {
        var reports = new List<string>();
        foreach (string scenario in new[] { "clean", "failure", "stale", "stopping" })
        {
            int code = scenario == "failure" || scenario == "stopping" ? 7 : 0;
            using var process = Process.Start(new ProcessStartInfo(commandInterpreter, "/c exit " + code)
                { UseShellExecute = false, CreateNoWindow = true });
            var monitor = new RelayMonitorVerification { m_ProcessHandle = process };
            if (scenario == "stopping") monitor.m_State.Status = RelayStatus.Stopping;
            monitor.SetupProcessMonitoring();
            Check(process.WaitForExit(5000), "Test child did not exit.");
            Check(SpinWait.SpinUntil(() => EditorTask.delayCall != null, 5000), "Exit callback was not queued.");
            using var replacement = new Process();
            if (scenario == "stale") monitor.m_ProcessHandle = replacement;
            Interlocked.Exchange(ref EditorTask.delayCall, null).Invoke();
            if (scenario == "clean")
                Check(monitor.m_State.Status == RelayStatus.Stopped && monitor.error == null && monitor.cleanups == 1 && monitor.clears == 1, "Clean shutdown reported as failure.");
            if (scenario == "failure")
                Check(monitor.m_State.Status == RelayStatus.Failed && monitor.error.EndsWith("code=7") && monitor.cleanups == 1, "Actual process failure was hidden.");
            if (scenario == "stale")
                Check(monitor.m_State.Status == RelayStatus.Running && ReferenceEquals(monitor.m_ProcessHandle, replacement) && monitor.cleanups == 0, "Stale exit corrupted replacement process.");
            if (scenario == "stopping")
                Check(monitor.m_State.Status == RelayStatus.Stopping && monitor.cleanups == 0, "Intentional shutdown produced a second failure.");
            reports.Add("PASS: relay exit scenario " + scenario);
        }
        return reports.ToArray();
    }
}
'@
Add-Type -TypeDefinition $harness.Replace('__MONITORING_METHOD__', $method)
[RelayMonitorVerification]::Run((Join-Path $env:SystemRoot 'System32/cmd.exe'))
