param(
    [Parameter(Mandatory = $true)][string]$Pack,
    [Parameter(Mandatory = $true)][string]$ReleaseUrl,
    [string]$Output
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$packFile = Get-Item -LiteralPath $Pack
if ($packFile.PSIsContainer -or $packFile.Extension -ine '.mrpack') {
    throw 'Select a Modrinth .mrpack file.'
}
$url = [Uri]$ReleaseUrl
if (-not $url.IsAbsoluteUri -or $url.Scheme -ne 'https' -or -not $url.IsDefaultPort -or $url.UserInfo -or $url.Query -or $url.Fragment) {
    throw 'Provide a direct HTTPS GitHub download URL for the .mrpack.'
}
$releaseAsset = $url.Host -eq 'github.com' -and $url.AbsolutePath -match '^/[^/]+/[^/]+/releases/download/[^/]+/.+\.mrpack$'
$pinnedRawFile = $url.Host -eq 'raw.githubusercontent.com' -and $url.AbsolutePath -match '^/[^/]+/[^/]+/[0-9a-f]{40}/.+\.mrpack$'
if (!$releaseAsset -and !$pinnedRawFile) {
    throw 'Use a GitHub release asset URL or a raw GitHub file URL pinned to its full commit SHA.'
}
$zip = [IO.Compression.ZipFile]::OpenRead($packFile.FullName)
try {
    $entry = $zip.GetEntry('modrinth.index.json')
    if ($null -eq $entry) { throw 'The file is not a Modrinth modpack.' }
    $reader = [IO.StreamReader]::new($entry.Open())
    try { $index = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
} finally { $zip.Dispose() }
if ($index.formatVersion -ne 1 -or $index.game -ne 'minecraft' -or $index.name -cne 'Exemplar: Origins' -or
    [string]::IsNullOrWhiteSpace($index.versionId)) {
    throw 'The exported modpack must have the name Exemplar: Origins and a version ID.'
}
# Each game version has its own feed. The same list is in .github/scripts/publish_pack.py.
$feed = if ($index.dependencies.minecraft -eq '1.21.1' -and $index.dependencies.neoforge) { 'exemplar-update-1.21.1.json' }
    elseif ($index.dependencies.minecraft -eq '1.20.1' -and $index.dependencies.'fabric-loader') { 'exemplar-update.json' }
    else { throw 'No installer can use the game or loader version of this pack.' }
if (!$Output) { $Output = $feed }
if ((Split-Path $Output -Leaf) -like 'exemplar-update*.json' -and (Split-Path $Output -Leaf) -ne $feed) { throw "This pack belongs in $feed." }
$update = [ordered]@{
    versionId = $index.versionId
    packUrl = $url.AbsoluteUri
    sha512 = (Get-FileHash -LiteralPath $packFile.FullName -Algorithm SHA512).Hash.ToLowerInvariant()
    fileSize = $packFile.Length
}
$outputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
[IO.File]::WriteAllText($outputPath, ($update | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
Write-Output "Wrote $outputPath. Upload it to your repository's main branch."
