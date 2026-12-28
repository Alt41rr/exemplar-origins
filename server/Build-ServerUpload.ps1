# Only for the old pack 1.2.10 (Minecraft 1.20.1, Fabric). It refuses every other version.
param(
    [string]$Pack = (Join-Path $PSScriptRoot '../packs/Exemplar.Origins.1.2.10.mrpack'),
    [string]$Output = (Join-Path $PSScriptRoot '../server-upload-1.2.10')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$Pack = (Resolve-Path -LiteralPath $Pack).Path
$Output = [IO.Path]::GetFullPath($Output)
if (Test-Path -LiteralPath $Output) { throw 'Output already exists. Choose a new output directory.' }
$bridge = Join-Path $PSScriptRoot 'exemplar-auth-bridge-1.0.0.jar'
if (!(Test-Path -LiteralPath $bridge)) { throw 'Auth Bridge JAR is missing.' }
$zip = [IO.Compression.ZipFile]::OpenRead($Pack)
try {
    $reader = [IO.StreamReader]::new($zip.GetEntry('modrinth.index.json').Open())
    try { $index = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
    if ($index.name -ne 'Exemplar: Origins' -or $index.versionId -ne '1.2.10') { throw 'Unexpected pack version.' }
    $mods = Join-Path $Output 'mods'
    [IO.Directory]::CreateDirectory($mods) | Out-Null
    foreach ($file in $index.files) {
        if ($file.env.server -eq 'unsupported') { continue }
        if ($file.path -notmatch '^mods/[^/\\]+\.jar$') { throw "Invalid mod path $($file.path)" }
        $destination = Join-Path $Output $file.path
        Invoke-WebRequest -UseBasicParsing -Uri $file.downloads[0] -OutFile $destination
        if ((Get-FileHash -LiteralPath $destination -Algorithm SHA512).Hash -ne $file.hashes.sha512) {
            throw "Hash mismatch for $($file.path). Delete the incomplete output before retrying."
        }
    }
    Copy-Item -LiteralPath $bridge -Destination $mods
    # Our own mods are inside the pack.
    foreach ($entry in $zip.Entries) {
        if ($entry.FullName -notmatch '^overrides/mods/[^/\\]+\.jar$') { continue }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $mods $entry.Name))
    }
    foreach ($prefix in @('overrides/config/', 'server-overrides/config/', 'overrides/kubejs/data/')) {
        foreach ($entry in $zip.Entries) {
            if (!$entry.FullName.StartsWith($prefix) -or $entry.FullName.EndsWith('/')) { continue }
            $relative = $entry.FullName.Substring($prefix.Length)
            if ($relative -match '(^|[/\\])\.\.([/\\]|$)|[:\\]') { throw 'Invalid config path.' }
            $folder = if ($prefix -like '*kubejs*') { 'kubejs/data' } else { 'config' }
            $destination = Join-Path (Join-Path $Output $folder) $relative
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
            $source = $entry.Open()
            $target = [IO.File]::Create($destination)
            try { $source.CopyTo($target) } finally { $target.Dispose(); $source.Dispose() }
        }
    }
} finally { $zip.Dispose() }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'exemplar_pack_check.json') -Destination (Join-Path $Output 'config')
Write-Output "Server files are ready in $Output"
