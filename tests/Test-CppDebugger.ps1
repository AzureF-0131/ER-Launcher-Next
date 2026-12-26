param(
    [Parameter(Mandatory = $true)]
    [string]$LauncherPath,
    [Parameter(Mandatory = $true)]
    [string]$CompilerPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;

public sealed class GdbStopQueue {
    private readonly BlockingCollection<object> stops = new BlockingCollection<object>();
    private void Record(object value) { stops.Add(value); }

    public void Subscribe(object session) {
        EventInfo stopped = session.GetType().GetEvent("Stopped");
        var argument = Expression.Parameter(stopped.EventHandlerType.GetMethod("Invoke").GetParameters()[0].ParameterType);
        MethodInfo record = GetType().GetMethod("Record", BindingFlags.Instance | BindingFlags.NonPublic);
        var callback = Expression.Lambda(stopped.EventHandlerType,
            Expression.Call(Expression.Constant(this), record, Expression.Convert(argument, typeof(object))), argument);
        stopped.AddEventHandler(session, callback.Compile());
    }

    public object Next() {
        object stop;
        if (!stops.TryTake(out stop, 10000)) throw new TimeoutException("GDB did not report a source stop.");
        return stop;
    }
}
'@

function Require([bool]$Ok, [string]$Message) {
    if (-not $Ok) { throw $Message }
}

$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$compilerType = $assembly.GetType('ErrorReportLauncher.CppFlowCompiler', $true)
$sessionType = $assembly.GetType('ErrorReportLauncher.GdbSession', $true)
$debuggerType = $assembly.GetType('ErrorReportLauncher.CppDebugForm', $true)
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$onStopped = $debuggerType.GetMethod('OnStoppedAsync', $flags)
$popupType = $assembly.GetType('ErrorReportLauncher.PopupDefinition', $true)
$config = [Activator]::CreateInstance($assembly.GetType('ErrorReportLauncher.PlayerConfig', $true))
$popup = [Activator]::CreateInstance($popupType)
$popup.CallName = 'popup1'
$config.Popups.Add($popup)
$compiler = [Activator]::CreateInstance($compilerType, [object[]]@($CompilerPath.PSObject.BaseObject))
$code = @'
#include "PopupFlow.h"
#include <windows.h>
int helper(int n) {
    volatile int result = n + 2;
    return result;
}
void RunFlow() {
    volatile int value = 1;
    value = helper(value);
    Sleep(30000);
}
'@
$build = $null
$session = $null
$owner = $null
$dialog = $null
try {
    $build = $compilerType.GetMethod('BuildForDebug').Invoke($compiler,
        [object[]]@($config.Popups.PSObject.BaseObject, $code.PSObject.BaseObject, $null))
    $session = [Activator]::CreateInstance($sessionType, [object[]]@($build.DebuggerPath, $build.Directory))
    $stops = [GdbStopQueue]::new()
    $stops.Subscribe($session)
    $null = $session.StartAsync().GetAwaiter().GetResult()
    $entry = $stops.Next()
    Require ($entry.Reason -eq 'breakpoint-hit' -and $entry.Line -eq 8) 'RunFlow did not stop on its first executable line.'
    $null = $session.StepOverAsync().GetAwaiter().GetResult()
    $call = $stops.Next()
    Require ($call.Line -eq 9) 'Step Over did not advance to the next source line.'
    $null = $session.StepIntoAsync().GetAwaiter().GetResult()
    $helper = $stops.Next()
    Require ($helper.Line -eq 4) 'Step Into did not stop inside the helper function.'
    $null = $session.StepOutAsync().GetAwaiter().GetResult()
    $after = $stops.Next()
    Require ($after.Line -in @(9, 10)) 'Step Out did not return to RunFlow.'

    $owner = [Windows.Forms.Form]::new()
    $dialog = [Activator]::CreateInstance($debuggerType, [object[]]@($owner, $build, $code.PSObject.BaseObject))
    $null = $onStopped.Invoke($dialog, [object[]]@($helper)).GetAwaiter().GetResult()
    $source = $debuggerType.GetField('_source', $flags).GetValue($dialog)
    Require ($source.SelectedText.Trim() -ceq 'volatile int result = n + 2;') 'The debugger did not highlight the stopped line.'

    $player = [IO.Path]::Combine($build.Directory, 'player.exe')
    $target = Get-Process -Name player -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -ieq $player } | Select-Object -First 1
    Require ($null -ne $target) 'Could not locate the exact test player.'
    $null = $session.ContinueAsync().GetAwaiter().GetResult()
    $null = $session.StopAsync().GetAwaiter().GetResult()
    Require ($target.WaitForExit(3000)) 'Stopping GDB left the test player running.'
    Write-Output 'GDB start, Step Over, Step Into, Step Out, source highlighting, and stopping the running target passed.'
} finally {
    if ($dialog) { $dialog.Dispose() }
    if ($owner) { $owner.Dispose() }
    if ($session) { $session.Dispose() }
    if ($build) { $build.Dispose() }
}

$shortFlow = @'
#include "PopupFlow.h"
void RunFlow() {
    volatile int value = 1;
    value = value + 1;
}
'@
$build = $compilerType.GetMethod('BuildForDebug').Invoke($compiler,
    [object[]]@($config.Popups.PSObject.BaseObject, $shortFlow.PSObject.BaseObject, $null))
try {
    foreach ($command in @('StepOverAsync', 'StepOutAsync')) {
        $session = $null
        $owner = $null
        $dialog = $null
        try {
            $session = [Activator]::CreateInstance($sessionType, [object[]]@($build.DebuggerPath, $build.Directory))
            $stops = [GdbStopQueue]::new()
            $stops.Subscribe($session)
            $owner = [Windows.Forms.Form]::new()
            $dialog = [Activator]::CreateInstance($debuggerType, [object[]]@($owner, $build, $shortFlow.PSObject.BaseObject))
            $debuggerType.GetField('_session', $flags).SetValue($dialog, $session)
            $null = $session.StartAsync().GetAwaiter().GetResult()
            Require ($stops.Next().File -eq 'flow.cpp') 'The test must start at RunFlow.'
            for ($i = 0; $i -lt 5; $i++) {
                $null = $sessionType.GetMethod($command).Invoke($session, $null).GetAwaiter().GetResult()
                $next = $stops.Next()
                if ($next.File -ne 'flow.cpp') { break }
            }
            Require ($next.File -eq 'PopupFlow.cpp') "$command did not return to the generated entry point."

            $autoResume = $onStopped.Invoke($dialog, [object[]]@($next))
            # The debugger form captures the WinForms synchronization context.
            $wait = [Diagnostics.Stopwatch]::StartNew()
            while (!$autoResume.IsCompleted -and $wait.ElapsedMilliseconds -lt 12000) {
                [Windows.Forms.Application]::DoEvents()
                Start-Sleep -Milliseconds 10
            }
            Require $autoResume.IsCompleted "The debugger did not resume automatically after $command."
            $null = $autoResume.GetAwaiter().GetResult()
            $stop = $stops.Next()
            Require ($stop.Reason -eq 'exited-normally') "The player did not exit after $command."
            $null = $onStopped.Invoke($dialog, [object[]]@($stop)).GetAwaiter().GetResult()

            $source = $debuggerType.GetField('_source', $flags).GetValue($dialog)
            $status = $debuggerType.GetField('_status', $flags).GetValue($dialog)
            $expected = $assembly.GetType('ErrorReportLauncher.UiStrings').GetProperty('DebugFlowCompleted').GetValue($null)
            # RichEdit exposes LF even when the PowerShell fixture was checked out with CRLF.
            Require ($source.Text.TrimEnd() -ceq $shortFlow.Replace("`r`n", "`n").TrimEnd()) 'The debugger replaced the flow source with generated code.'
            Require ($status.Text -ceq $expected) 'The debugger did not report normal completion.'
            Write-Output "$command out of RunFlow skipped the generated entry point and displayed normal completion."
        } finally {
            if ($dialog) { $dialog.Dispose() } elseif ($session) { $session.Dispose() }
            if ($owner) { $owner.Dispose() }
        }
    }
} finally {
    $build.Dispose()
}
