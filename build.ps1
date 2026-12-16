# Builds dist\Loadout.exe: one file with the page, the catalog and WebView2 packed inside.
# Uses the C# compiler that ships with Windows. No SDK needed.
$ErrorActionPreference = 'Stop'
$r = $PSScriptRoot
Remove-Item "$r\build" -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force "$r\dist", "$r\build" | Out-Null
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::Open("$r\build\app.zip", 'Create')
Get-ChildItem "$r\app" -Recurse -File | Sort-Object FullName | ForEach-Object {
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $_.FullName.Substring("$r\app\".Length).Replace('\', '/'), 'Optimal')
}
$zip.Dispose()
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:winexe /platform:x64 "/out:$r\dist\Loadout.exe" `
    "/win32icon:$r\src\Loadout.ico" "/win32manifest:$r\src\Loadout.manifest" "/resource:$r\build\app.zip,app.zip" `
    /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll `
    "/r:$r\app\bin\Microsoft.Web.WebView2.Core.dll" "/r:$r\app\bin\Microsoft.Web.WebView2.WinForms.dll" `
    "$r\src\Loadout.cs" "$r\src\Online.cs" "$r\src\Folders.cs"
if ($LASTEXITCODE) { throw 'Build failed' }
