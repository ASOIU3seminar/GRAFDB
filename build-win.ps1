# Сборка оконного демо MetaGraph.Demo.Win (WinForms) без NuGet restore.
$ErrorActionPreference = 'Stop'

$dotnet  = 'C:\Program Files\dotnet\dotnet.exe'
$csc     = 'C:\Program Files\dotnet\sdk\10.0.300\Roslyn\bincore\csc.dll'
$refCore = 'C:\Program Files\dotnet\packs\Microsoft.NETCore.App.Ref\10.0.8\ref\net10.0'
$refWin  = 'C:\Program Files\dotnet\packs\Microsoft.WindowsDesktop.App.Ref\10.0.8\ref\net10.0'
$root    = Split-Path -Parent $MyInvocation.MyCommand.Path
$out     = Join-Path $root 'build'

$refs = ((Get-ChildItem "$refCore\*.dll") + (Get-ChildItem "$refWin\*.dll") |
    ForEach-Object { "-r:`"$($_.FullName)`"" }) -join ' '

$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $dotnet
$psi.Arguments = "exec `"$csc`" -nologo -nullable:enable -langversion:latest -target:winexe " +
    "$refs -r:`"$out\FuzzyLib.dll`" -r:`"$out\MetaGraph.dll`" " +
    "-out:`"$out\MetaGraph.Demo.Win.dll`" -recurse:`"$root\src\MetaGraph.Demo.Win\*.cs`""
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$psi.UseShellExecute = $false
$p = [System.Diagnostics.Process]::Start($psi)
$stdout = $p.StandardOutput.ReadToEnd()
$stderr = $p.StandardError.ReadToEnd()
$p.WaitForExit()
if ($stdout) { Write-Host $stdout }
if ($stderr) { Write-Host $stderr -ForegroundColor Red }
if ($p.ExitCode -ne 0) { throw "csc failed with code $($p.ExitCode)" }

@'
{
  "runtimeOptions": {
    "tfm": "net10.0",
    "frameworks": [
      { "name": "Microsoft.NETCore.App", "version": "10.0.8" },
      { "name": "Microsoft.WindowsDesktop.App", "version": "10.0.8" }
    ]
  }
}
'@ | Set-Content -Encoding utf8 "$out\MetaGraph.Demo.Win.runtimeconfig.json"

Write-Host "`nСборка готова: $out\MetaGraph.Demo.Win.dll" -ForegroundColor Green
