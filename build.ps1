$ErrorActionPreference='Stop'
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refs="/r:"+(Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\10.*\Windows.winmd" | Sort-Object FullName | Select-Object -Last 1).FullName
& "$fx\csc.exe" /nologo /utf8output /r:System.Runtime.dll /optimize+ /target:winexe /win32icon:LumaSnap.ico /out:LumaSnap.exe /r:System.Runtime.WindowsRuntime.dll /r:System.Runtime.InteropServices.WindowsRuntime.dll $refs Snap.cs Recording.cs Tray.cs Developer.cs Interaction.cs PinView.cs VideoOverlay.cs CaptureTabs.cs RecordingFile.cs
if($LASTEXITCODE){throw 'Build failed'}
