param(
    [Parameter(Mandatory, Position = 0)]
    [ValidateSet('Start', 'Stop', 'Signal')]
    [string] $Action,
    [string] $ServiceName
)

$ErrorActionPreference = 'Stop'
$data = Join-Path $PSScriptRoot 'ServerData'
$world = Join-Path $data 'spacetime-3100'
$run = Join-Path $data 'launcher-3100'
$statePath = Join-Path $run 'processes.json'
$dbUrl = 'http://127.0.0.1:3100'
$apiUrl = 'http://localhost:8080'
$space = Join-Path $env:LOCALAPPDATA 'SpacetimeDB\bin\2.16.3\spacetimedb-standalone.exe'
$dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
$mapPath = Join-Path (Split-Path $env:LOCALAPPDATA) 'LocalLow\ClockworkLabs\BitCraft'

# Keep each service in a private, hidden console so Stop can signal it without terminating other apps.
Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

public static class BitCraftConsole {
    [StructLayout(LayoutKind.Sequential)]
    struct SecurityAttributes {
        public int Size;
        public IntPtr Descriptor;
        public int Inherit;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo {
        public int Size;
        public string Reserved, Desktop, Title;
        public int X, Y, XSize, YSize, XCount, YCount, Fill, Flags;
        public short ShowWindow, ReservedSize;
        public IntPtr ReservedBytes, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo {
        public IntPtr Process, Thread;
        public int Pid, Tid;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFile(string path, uint access, uint share, ref SecurityAttributes attributes,
        int creation, int flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcess(string app, StringBuilder command, IntPtr processAttributes,
        IntPtr threadAttributes, bool inherit, uint flags, IntPtr environment, string directory,
        ref StartupInfo startup, out ProcessInfo process);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool FreeConsole();
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AttachConsole(int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern uint GetConsoleProcessList([Out] int[] ids, uint count);
    [DllImport("kernel32.dll")]
    static extern int GetCurrentProcessId();
    delegate bool ControlHandler(uint signal);
    static readonly ControlHandler IgnoreSignal = delegate { return true; };
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetConsoleCtrlHandler(ControlHandler handler, bool add);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GenerateConsoleCtrlEvent(uint signal, uint group);

    public static int Start(string exe, string command, string directory, string log) {
        var security = new SecurityAttributes { Size = Marshal.SizeOf(typeof(SecurityAttributes)), Inherit = 1 };
        var output = CreateFile(log, 0x40000000, 1, ref security, 2, 0x80, IntPtr.Zero);
        if (output == new IntPtr(-1)) throw new Win32Exception();
        try {
            var input = CreateFile("NUL", 0x80000000, 3, ref security, 3, 0x80, IntPtr.Zero);
            if (input == new IntPtr(-1)) throw new Win32Exception();
            try {
                var startup = new StartupInfo {
                    Size = Marshal.SizeOf(typeof(StartupInfo)), Flags = 0x101,
                    Input = input, Output = output, Error = output
                };
                ProcessInfo process;
                if (!CreateProcess(exe, new StringBuilder(command), IntPtr.Zero, IntPtr.Zero, true,
                    0x10, IntPtr.Zero, directory, ref startup, out process)) throw new Win32Exception();
                CloseHandle(process.Thread);
                CloseHandle(process.Process);
                return process.Pid;
            } finally { CloseHandle(input); }
        } finally { CloseHandle(output); }
    }

    public static void Signal(int pid, uint signal, int timeout) {
        var ids = new int[2];
        int self = GetCurrentProcessId();
        using (var process = System.Diagnostics.Process.GetProcessById(pid)) {
            FreeConsole();
            try {
                if (!AttachConsole(pid)) throw new Win32Exception();
                if (GetConsoleProcessList(ids, 2) != 2 || !Array.Exists(ids, x => x == pid) ||
                    !Array.Exists(ids, x => x == self))
                    throw new InvalidOperationException("Refusing to signal a shared console.");
                if (!SetConsoleCtrlHandler(IgnoreSignal, true) || !GenerateConsoleCtrlEvent(signal, 0))
                    throw new Win32Exception();
                process.WaitForExit(timeout);
            } finally { FreeConsole(); }
        }
    }
}
'@

function New-ServiceSpec($name, $exe, $directory, $argsList, $marker, $ports) {
    $command = (@($exe) + $argsList | ForEach-Object { '"' + $_ + '"' }) -join ' '
    @{
        Name = $name; Exe = $exe; Dir = $directory; Command = $command; Ready = $marker
        Ports = $ports; Log = Join-Path $run "$name.log"
    }
}

function New-DotnetSpec($name, $subdir, $dll, $argsList, $marker, $ports) {
    $directory = Join-Path $PSScriptRoot $subdir
    $binary = Join-Path $directory $dll
    $spec = New-ServiceSpec $name $dotnet $directory (@($binary) + $argsList) $marker $ports
    $spec.Binary = $binary
    $spec
}

$mapArgs = @("--GlobalServer=$dbUrl", '--GlobalModule=bitcraft-global', "--LocalFilePath=$mapPath", '--OnlySaveLocally=true')
$services = @(
    (New-ServiceSpec 'spacetime' $space $data @('start', '--listen-addr', '127.0.0.1:3100',
        '--data-dir', $world, '--jwt-priv-key-path', "$world\bitcraft-jwt.pkcs8.pem",
        '--jwt-pub-key-path', "$world\bitcraft-jwt.pub", '--non-interactive') '' @(3100))
    (New-DotnetSpec 'api' 'ApiServer' 'bin\Release\net8.0\ApiServer.dll' @("--urls=$apiUrl",
        "--GlobalModuleUri=$dbUrl", '--GlobalModuleName=bitcraft-global', '--EnableLocalFreeHexite=true') `
        'Subscribed to global module' @(8080))
    (New-DotnetSpec 'relay' 'ServerData\build\RelayServer' 'bin\Debug\net8.0\bitcraft-relay-server.dll' `
        @('--GlobalModule:Id=0', "--GlobalModule:Host=$dbUrl", '--GlobalModule:Module=bitcraft-global',
        '--PrometheusHostname=localhost') 'Module 1 subscription applied' @(12030))
    (New-DotnetSpec 'mobs' 'MobMonitorClient' 'bin\Debug\net8.0\MobMonitorClient.dll' `
        @('1', '-server', $dbUrl, '-global-module', 'bitcraft-global', '-prometheusPort', '12044') `
        '^Starting process' @(12044))
    (New-DotnetSpec 'environment-map' 'WorldMapClient\EnvironmentMapperClient' `
        'bin\Debug\net8.0\EnvironmentMapperClient.dll' $mapArgs 'Saving resource map data v1' @(12031))
    (New-DotnetSpec 'empire-map' 'WorldMapClient\EmpireMapperClient' `
        'bin\Debug\net8.0\EmpireMapperClient.dll' $mapArgs 'Completed empire map generation' @(12032))
)

function Read-Process($id) {
    Get-CimInstance Win32_Process -Filter "ProcessId = $id"
}

function Get-OwnedProcess($service) {
    $entry = $state[$service.Name]
    if (!$entry) { return }
    $process = Read-Process ([int]$entry.Id)
    if ($process -and $process.CreationDate.ToUniversalTime().Ticks -eq [long]$entry.Started) {
        if ($process.ExecutablePath -ne $service.Exe -or $process.CommandLine -cne $service.Command) {
            throw "Cannot verify ownership of $($service.Name) (PID $($entry.Id)); refusing to signal it."
        }
        [Diagnostics.Process]::GetProcessById([int]$entry.Id)
    }
}

function Save-State {
    ConvertTo-Json -InputObject $state -Depth 3 | Set-Content -LiteralPath "$statePath.tmp" -Encoding UTF8
    Move-Item -LiteralPath "$statePath.tmp" -Destination $statePath -Force
}

function Read-State {
    $loaded = @{}
    if (Test-Path -LiteralPath $statePath) {
        $saved = Get-Content -Raw -LiteralPath $statePath | ConvertFrom-Json
        foreach ($entry in $saved.PSObject.Properties) { $loaded[$entry.Name] = $entry.Value }
    }
    $loaded
}

function Test-Listener($port) {
    # Includes IPv4/IPv6 and HTTP.sys listeners.
    [bool]([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners() |
        Where-Object Port -eq $port)
}

function Test-Ready($service) {
    try {
        switch ($service.Name) {
            'spacetime' {
                $response = Invoke-WebRequest -UseBasicParsing -TimeoutSec 2 "$dbUrl/v1/ping"
                if ($response.StatusCode -ne 200) { return $false }
                foreach ($module in 'bitcraft-global', 'bitcraft-1') {
                    $response = Invoke-WebRequest -UseBasicParsing -TimeoutSec 2 "$dbUrl/v1/database/$module/identity"
                    if ($response.StatusCode -ne 200) { return $false }
                }
                return $true
            }
            'api' {
                $config = Invoke-RestMethod -TimeoutSec 2 "$apiUrl/config-get"
                $info = Invoke-RestMethod -TimeoutSec 2 "$apiUrl/global-module/get-connection-info"
                if ($null -eq $config.steamAuthenticationEnabled -or $info.name -ne 'bitcraft-global' -or
                    $info.uri -ne $dbUrl) { return $false }
            }
            'relay' {
                $response = Invoke-WebRequest -UseBasicParsing -TimeoutSec 2 'http://localhost:12030/metrics'
                if ($response.Content -notmatch 'bitcraft_relay_') { return $false }
            }
        }
        # Read startup markers, not a possibly stale map file or a bare metrics response.
        [bool](Get-Content -LiteralPath $service.Log -TotalCount 3000 |
            Select-String -Pattern $service.Ready -Quiet)
    } catch { $false }
}

function Start-ServiceProcess($service) {
    $previous = @{}
    $environment = switch ($service.Name) {
        'api' { @{ GlobalModuleAuthToken = $token; ASPNETCORE_ENVIRONMENT = 'Development' } }
        'mobs' { @{ SPACETIME_AUTH_TOKEN = $null } }
        { $_ -like '*-map' } {
            @{ BITCRAFT_WMC_GLOBALSERVER = $null; BITCRAFT_WMC_GLOBALMODULE = $null; BITCRAFT_WMC_AUTH_TOKEN = $null }
        }
        default { @{} }
    }
    try {
        foreach ($name in $environment.Keys) {
            $previous[$name] = [Environment]::GetEnvironmentVariable($name)
            [Environment]::SetEnvironmentVariable($name, $environment[$name])
        }
        $id = [BitCraftConsole]::Start($service.Exe, $service.Command, $service.Dir, $service.Log)
    } finally {
        foreach ($name in $previous.Keys) { [Environment]::SetEnvironmentVariable($name, $previous[$name]) }
    }
    $process = Read-Process $id
    if (!$process) { throw "$($service.Name) exited during startup. See $($service.Log)." }
    $state[$service.Name] = @{ Id = $id; Started = [string]$process.CreationDate.ToUniversalTime().Ticks }
    Save-State
}

function Stop-ServiceProcess($service) {
    $process = Get-OwnedProcess $service
    if ($process) {
        try {
            if (!$process.HasExited) {
                # Signal from a separate private console; the batch menu must never receive Ctrl+C.
                $powershell = Join-Path $PSHOME 'powershell.exe'
                $log = Join-Path $run 'shutdown.log'
                $command = "`"$powershell`" -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" Signal -ServiceName $($service.Name)"
                $id = [BitCraftConsole]::Start($powershell, $command, $run, $log)
                $worker = [Diagnostics.Process]::GetProcessById($id)
                try {
                    if (!$worker.WaitForExit(45000) -or !$process.WaitForExit(3000)) {
                        throw "$($service.Name) did not exit. See $log."
                    }
                } finally {
                    $worker.Dispose()
                }
            }
            Write-Host "Stopped $($service.Name)."
        } finally { $process.Dispose() }
    }
    $state.Remove($service.Name)
    Save-State
}

function Wait-Ready($service) {
    $deadline = [DateTime]::UtcNow.AddSeconds(120)
    do {
        $process = Get-OwnedProcess $service
        if (!$process) { throw "$($service.Name) exited during startup. See $($service.Log)." }
        $process.Dispose()
        if (Test-Ready $service) { return }
        Start-Sleep -Milliseconds 750
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "$($service.Name) did not become ready. See $($service.Log)."
}

$lock = $null
try {
    if ($Action -eq 'Signal') {
        $state = Read-State
        $target = $services | Where-Object { $_.Name -eq $ServiceName }
        if (!$target) { throw 'Unknown BitCraft service.' }
        $process = Get-OwnedProcess $target
        if ($process) {
            try {
                [BitCraftConsole]::Signal($process.Id, 0, 6000)
                if (!$process.HasExited) { [BitCraftConsole]::Signal($process.Id, 1, 12000) }
            } finally { $process.Dispose() }
        }
        exit
    }
    if (!(Test-Path -LiteralPath "$world\replicas" -PathType Container)) {
        throw "No existing Dev1x1 database found at $world. This launcher does not initialize worlds."
    }
    [void][IO.Directory]::CreateDirectory($run)
    $lock = [IO.File]::Open((Join-Path $run 'launcher.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
    $state = Read-State
    $owned = @{}
    foreach ($service in $services) {
        $process = Get-OwnedProcess $service
        if ($process) {
            $owned[$service.Name] = $true
            $process.Dispose()
        } elseif ($Action -eq 'Start') {
            foreach ($port in $service.Ports) {
                if (Test-Listener $port) {
                    throw "Port $port is in use by a process not started by this launcher. Nothing was stopped or replaced."
                }
            }
        }
    }
    if ($Action -eq 'Stop') {
        for ($i = $services.Length - 1; $i -ge 0; $i--) { Stop-ServiceProcess $services[$i] }
        foreach ($service in $services) {
            foreach ($port in $service.Ports) {
                if (Test-Listener $port) { Write-Warning "Port $port still has a listener not managed by this launcher." }
            }
        }
        Write-Host 'Launcher-managed BitCraft services are stopped.'
    } else {
        $required = @("$world\bitcraft-jwt.pkcs8.pem", "$world\bitcraft-jwt.pub", "$data\spacetime-cli.toml")
        $required += $services | ForEach-Object { $_.Exe; if ($_.Binary) { $_.Binary } }
        foreach ($path in $required | Select-Object -Unique) {
            if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing local setup file: $path" }
        }
        $match = [regex]::Match((Get-Content -Raw -LiteralPath "$data\spacetime-cli.toml"),
            '(?m)^\s*spacetimedb_token\s*=\s*"([^"]+)"')
        if (!$match.Success) { throw 'The existing module owner token was not found in ServerData\spacetime-cli.toml.' }
        $token = $match.Groups[1].Value
        [void][IO.Directory]::CreateDirectory($mapPath)
        $started = @()
        try {
            foreach ($service in $services) {
                if (!$owned[$service.Name]) {
                    Write-Host "Starting $($service.Name)..."
                    Start-ServiceProcess $service
                    $started += $service
                }
                Wait-Ready $service
                Write-Host "Ready: $($service.Name)"
            }
        } catch {
            for ($i = $started.Length - 1; $i -ge 0; $i--) { Stop-ServiceProcess $started[$i] }
            throw
        }
        Write-Host 'BitCraft Dev1x1 is ready. Press Play in Unity and select Local.'
    }
} catch {
    Write-Host "BitCraft server: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
} finally {
    if ($lock) { $lock.Dispose() }
}
