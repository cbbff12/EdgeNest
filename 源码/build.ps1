param([switch]$Test, [string]$Name = "..\栖边")
$ErrorActionPreference = "Stop"
Set-Location -LiteralPath $PSScriptRoot
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$refs = @('/nologo','/optimize+', '/codepage:65001', '/platform:x64', '/r:System.Core.dll', '/r:System.Xml.dll',
    '/r:System.Drawing.dll','/r:System.Windows.Forms.dll', '/r:System.Xaml.dll',
    "/r:$framework\WPF\WindowsBase.dll", "/r:$framework\WPF\PresentationCore.dll", "/r:$framework\WPF\PresentationFramework.dll")
New-Item -ItemType Directory -Force -Path obj | Out-Null
& $csc @refs /out:obj\IconMaker.exe IconMaker.cs
if ($LASTEXITCODE -ne 0) { throw "Icon compilation failed" }
& .\obj\IconMaker.exe obj\Qibian.ico
if ($LASTEXITCODE -ne 0) { throw "Icon rendering failed" }
$inputs = @("App.cs","Design.cs","Model.cs","Native.cs","Dock.cs","Panel.cs","Board.cs","Position.cs","FolderEditor.cs","BarEditor.cs","RecycleBin.cs","/resource:Theme.xaml,Theme.xaml","/resource:obj\Qibian.ico,Qibian.ico","/win32icon:obj\Qibian.ico","/win32manifest:app.manifest")
$inputs += "StartItems.cs"
& $csc /target:winexe "/out:$Name.exe" @refs @inputs
if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
Copy-Item -LiteralPath App.config -Destination "$Name.exe.config" -Force
if ($Test) {
    & $csc /main:Qibian.Tests /out:obj\Tests.exe @refs @inputs Tests.cs
    if ($LASTEXITCODE -ne 0) { throw "Test compilation failed" }
    & .\obj\Tests.exe
    if ($LASTEXITCODE -ne 0) { throw "Tests failed" }
}
