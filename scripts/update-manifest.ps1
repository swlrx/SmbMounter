param([Parameter(Mandatory=$true)][string]$Installer)
$ErrorActionPreference = 'Stop'
$file = Get-Item -LiteralPath $Installer
[xml]$project = Get-Content -Raw (Join-Path $PSScriptRoot '..\SmbMounter.csproj')
$version = [string]$project.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$' -or $file.Name -cne "SmbMounter_Setup_$version.exe" -or $file.Length -le 0) {
    throw 'Installer name or size does not match the project version.'
}
$manifest = [ordered]@{ version = $version; file = $file.Name; size = $file.Length; sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
$path = Join-Path $file.DirectoryName 'SmbMounter-update.json'
[IO.File]::WriteAllText($path, ($manifest | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
Write-Output $path
