# Windows x64, .NET Framework 4.8, Node 22+. Demo by default. Never deploys.
param(
    [Parameter(Mandatory=$true)][string]$Destination,
    [string]$Kit,
    [string]$SdkArchive,
    [switch]$Smoke
)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Destination) { throw 'Choose a new output directory' }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$version = '1.0.3650.58'
$digest = '911A472128C82AC8BAA0C486C23342CC9DD6E7DC50D754E676726642CA065C60'
$stage = Join-Path ([IO.Path]::GetTempPath()) ('ViaTopiaBuild-' + [guid]::NewGuid().ToString('N'))
New-Item $stage -ItemType Directory | Out-Null
try {
    $package = Join-Path $PSScriptRoot 'package.mjs'
    if ($Kit) { node $package $stage $Kit } else { node $package $stage }
    if ($LASTEXITCODE) { throw 'Could not prepare desktop resources' }
    $zip = Join-Path $stage 'webview2.zip'
    if ($SdkArchive) {
        Copy-Item -LiteralPath $SdkArchive -Destination $zip
    } else {
        Invoke-WebRequest -UseBasicParsing -Uri "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg" -OutFile $zip
    }
    if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $digest) { throw 'Unexpected SDK digest' }
    $sdk = Join-Path $stage 'sdk'
    Expand-Archive -LiteralPath $zip -DestinationPath $sdk
    $lib = Join-Path $sdk 'lib/net462'
    $out = Join-Path $stage 'app'
    New-Item $out -ItemType Directory | Out-Null
    foreach ($dll in @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll')) {
        Copy-Item -LiteralPath (Join-Path $lib $dll) -Destination $out
    }
    Copy-Item -LiteralPath "$sdk/runtimes/win-x64/native/WebView2Loader.dll" -Destination $out
    foreach ($file in @('LICENSE.txt','NOTICE.txt')) { Copy-Item -LiteralPath "$sdk/$file" -Destination "$out\WebView2-$file" }

    # Pixel road and sunset, drawn on a 16 by 16 grid.
    Add-Type -AssemblyName System.Drawing
    $bmp = New-Object System.Drawing.Bitmap 64,64
    $graphics = [Drawing.Graphics]::FromImage($bmp)
    $colors = @{n='#101F35';b='#305580';y='#FFBD43';r='#F54057';w='#F3F7FF'}
    $rows = @('..nnnnnnnnnnnn..','.nnnnnnnnnnnnnn.','nnnnnnnyynnnnnnn','nnnnnyyyyyynnnnn',
        'nnnbnyyyyyynbnnn','nbnbnyyyyyynbbbn','nbbbnnnnnnnnbbbn','nbbbnnwwwwnnbbbn',
        'nnnnnwnnnnwnnnnn','nnnnnwnyynwnnnnn','nnnnwnnnnnnwnnnn','nnnwnnnnnnnnwnnn',
        'nnwnnnnyynnnnwnn','nwnnnnnyynnnnnwn','.rrrrrrrrrrrrrr.','..rrrrrrrrrrrr..')
    for ($y=0; $y -lt 16; $y++) {
        for ($x=0; $x -lt 16; $x++) {
            $code = [string]$rows[$y][$x]
            if ($code -eq '.') { continue }
            $brush = New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml($colors[$code]))
            $graphics.FillRectangle($brush,4*$x,4*$y,4,4)
            $brush.Dispose()
        }
    }
    $graphics.Dispose()
    $stream = New-Object IO.MemoryStream
    $bmp.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $icon = Join-Path $stage 'app.ico'
    $writer = New-Object IO.BinaryWriter ([IO.File]::Create($icon))
    $writer.Write([byte[]](0,0,1,0,1,0,64,64,0,0,1,0,32,0))
    $writer.Write([int]$stream.Length)
    $writer.Write([int]22)
    $writer.Write($stream.ToArray())
    $writer.Dispose()
    $stream.Dispose()

    $exe = Join-Path $out 'ViaTopia.Dispatcher.exe'
    & $compiler /nologo /utf8output /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$exe" "/win32icon:$icon" `
      "/win32manifest:$PSScriptRoot\app.manifest" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.CSharp.dll `
      "/r:$out\Microsoft.Web.WebView2.Core.dll" "/r:$out\Microsoft.Web.WebView2.WinForms.dll" `
      "/resource:$stage\index.html,index.html" "/resource:$stage\drill.html,drill.html" "/resource:$stage\scope.txt,scope.txt" `
      "$PSScriptRoot\Dispatcher.cs"
    if ($LASTEXITCODE) { throw 'Compilation failed' }
    if ($Smoke) {
        $app = Start-Process -FilePath $exe -ArgumentList '--smoke' -WindowStyle Hidden -PassThru
        if (!$app.WaitForExit(45000)) { throw 'Window check timed out' }
        if ($app.ExitCode -ne 0) { throw "Window check failed ($($app.ExitCode))" }
    }
    $target = New-Item -ItemType Directory -Path $Destination
    Copy-Item -Path "$out\*" -Destination $target.FullName
    Copy-Item -LiteralPath "$PSScriptRoot\README.md" -Destination $target.FullName
    Write-Output "Built $($target.FullName)"
} finally {
    $parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    if ((Split-Path -Parent $stage) -eq $parent -and (Split-Path -Leaf $stage) -match '^ViaTopiaBuild-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
}
