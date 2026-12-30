$ErrorActionPreference = "Stop"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$srcDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$outExe = Join-Path (Split-Path -Parent $srcDir) "Mixtape.exe"

& $csc `
    /nologo `
    /target:winexe `
    /optimize+ `
    /platform:anycpu `
    /out:"$outExe" `
    /win32icon:"$srcDir\app.ico" `
    /win32manifest:"$srcDir\app.manifest" `
    /reference:"$wpf\PresentationFramework.dll" `
    /reference:"$wpf\PresentationCore.dll" `
    /reference:"$wpf\WindowsBase.dll" `
    /reference:"$fw\System.Xaml.dll" `
    /reference:"$fw\System.Net.Http.dll" `
    /reference:"$fw\System.Web.Extensions.dll" `
    /reference:"$fw\System.IO.Compression.dll" `
    /reference:"$fw\System.IO.Compression.FileSystem.dll" `
    /reference:"$fw\System.Windows.Forms.dll" `
    "$srcDir\AssemblyInfo.cs" `
    "$srcDir\Models.cs" `
    "$srcDir\MetadataService.cs" `
    "$srcDir\YtDlpService.cs" `
    "$srcDir\MainWindow.cs" `
    "$srcDir\Program.cs"

if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}
Write-Host "Build succeeded: $outExe ($((Get-Item $outExe).Length) bytes)"
