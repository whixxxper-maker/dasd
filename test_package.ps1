$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$exe = Join-Path $root 'outputs\DASD-FIND-2026-12-08\DASD Injector.exe'
$assembly = [Reflection.Assembly]::LoadFile($exe)
$report = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'report.json') -Raw | ConvertFrom-Json
$stream = $assembly.GetManifestResourceStream('DASD.dll')
$sha = [Security.Cryptography.SHA256]::Create()
$embedded = ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-','').ToLowerInvariant()
$stream.Dispose()
$sha.Dispose()
if ($embedded -ne $report.sha256) { throw 'Embedded payload mismatch' }
$type = $assembly.GetType('Dasd.Payload')
$method = $type.GetMethod('Extract',[Reflection.BindingFlags]'NonPublic,Static',$null,[Type[]]@([string],[Func[bool]]),$null)
$testRoot = Join-Path $PSScriptRoot ('package-test-data\'+[Guid]::NewGuid().ToString('N'))
$closed = [Func[bool]] { return $false }
$open = [Func[bool]] { return $true }
$fresh = Join-Path $testRoot 'fresh'
$method.Invoke($null,[object[]]@([string]$fresh,$closed)) | Out-Null
if ((Get-FileHash -LiteralPath (Join-Path $fresh 'DASD.dll')).Hash.ToLowerInvariant() -ne $embedded) { throw 'Fresh extraction failed' }
$upgrade = Join-Path $testRoot 'upgrade'
New-Item -ItemType Directory -Force -Path $upgrade | Out-Null
$previous = Join-Path $root 'work\silent-limbs\DASD.dll'
Copy-Item -LiteralPath $previous -Destination (Join-Path $upgrade 'DASD.dll')
$config = Join-Path $upgrade 'dasd.actor.cfg'
[IO.File]::WriteAllText($config,'user settings preserved')
$configHash = (Get-FileHash -LiteralPath $config).Hash
$blocked = $false
try { $method.Invoke($null,[object[]]@([string]$upgrade,$open)) | Out-Null } catch { $blocked = $_.Exception.InnerException -is [IO.IOException] }
if (!$blocked) { throw 'Open game guard failed' }
$method.Invoke($null,[object[]]@([string]$upgrade,$closed)) | Out-Null
if ((Get-FileHash -LiteralPath (Join-Path $upgrade 'DASD.dll')).Hash.ToLowerInvariant() -ne $embedded) { throw 'Upgrade failed' }
if ((Get-FileHash -LiteralPath $config).Hash -ne $configHash) { throw 'Settings changed' }
$backups = @(Get-ChildItem -LiteralPath $upgrade -Filter '*.bak')
if ($backups.Count -ne 1 -or (Get-FileHash -LiteralPath $backups[0].FullName).Hash -ne (Get-FileHash -LiteralPath $previous).Hash) { throw 'Backup mismatch' }
$method.Invoke($null,[object[]]@([string]$upgrade,$closed)) | Out-Null
if (@(Get-ChildItem -LiteralPath $upgrade -Filter '*.bak').Count -ne 1) { throw 'Repeated upgrade' }
[ordered]@{version=$assembly.GetName().Version.ToString();exe_sha256=(Get-FileHash -LiteralPath $exe).Hash.ToLowerInvariant();dll_sha256=$embedded;embedded_matches=$true;fresh_extraction=$true;upgrade_preserves_config=$true;exact_backup=$true;idempotent=$true;running_game_guard=$true;gameplay_tested=$false} | ConvertTo-Json | Tee-Object -FilePath (Join-Path $PSScriptRoot 'package-validation.json')
