# Builds the installer from source/ with the C# compiler that is part of Windows.
# -Pack puts a modpack file inside, so players need only the installer.
param([string]$Output = (Join-Path $PSScriptRoot 'build/Exemplar.Origins.exe'), [string]$Pack)
$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'source'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Output)) | Out-Null
$references = 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Net.Http.dll', 'System.Web.Extensions.dll',
    'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll', 'System.Xaml.dll', 'Microsoft.CSharp.dll',
    'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll' | ForEach-Object { "/reference:$(Join-Path $framework $_)" }
if ($Pack) { $references += "/resource:$((Resolve-Path $Pack).ProviderPath),PackInside" }
& (Join-Path $framework 'csc.exe') /nologo /target:winexe /optimize+ /codepage:65001 "/out:$Output" "/win32icon:$source\Exemplar.ico" `
    "/resource:$source\GlassView.xaml,GlassView" "/resource:$source\Exemplar.ico,ExemplarIcon" "/resource:$source\Exemplar.png,ExemplarEmblem" `
    $references (Get-ChildItem $source -Filter *.cs | ForEach-Object FullName)
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
Write-Output "Built $Output"
