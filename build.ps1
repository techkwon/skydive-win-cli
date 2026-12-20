# 전체 빌드: 네이티브 런처(러스트) → 본체(C#) → dist\skydive-win-cli.exe
# 필요한 것: .NET SDK 8 이상, Rust(stable-x86_64-pc-windows-msvc)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force src\launcher, dist | Out-Null
rustc -C opt-level=s -C panic=abort -C strip=symbols -C target-feature=+crt-static launcher\main.rs -o src\launcher\skydive-broker-launch.exe
if ($LASTEXITCODE -ne 0) { throw "런처 빌드 실패" }
Remove-Item src\launcher\*.pdb -ErrorAction SilentlyContinue
dotnet build src\SkydiveWinCli.csproj -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "본체 빌드 실패" }
Copy-Item src\bin\Release\skydive-win-cli.exe dist\ -Force
"완료: dist\skydive-win-cli.exe ($((Get-Item dist\skydive-win-cli.exe).Length) 바이트)"
