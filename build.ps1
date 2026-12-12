$ErrorActionPreference='Stop'
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw '.NET Framework x64 compiler not found.' }
$wpf = Join-Path $fw 'WPF'
$out = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$exe = Join-Path $out 'KindleClickTurner.exe'
& $csc /nologo /target:winexe /platform:x64 /optimize+ "/r:$wpf\UIAutomationClient.dll" "/r:$wpf\UIAutomationTypes.dll" "/r:$wpf\WindowsBase.dll" "/out:$exe" (Join-Path $PSScriptRoot 'KindleClickTurner.cs')
if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)." }
$t=Start-Process -FilePath $exe -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
if ($t.ExitCode -ne 0) { throw "Self-test failed ($($t.ExitCode))." }
Write-Output 'Build and self-test passed (dist/KindleClickTurner.exe).'