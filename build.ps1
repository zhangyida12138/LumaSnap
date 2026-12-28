$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
 $fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
 $metadata=$env:LUMASNAP_WINMD
 if(!$metadata){$metadata=(Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\10.*\Windows.winmd" | Sort-Object FullName | Select-Object -Last 1).FullName}
 if(!$metadata){throw 'Install Windows SDK or set LUMASNAP_WINMD to Windows.winmd'}
 $refs="/r:"+$metadata
 & "$fx\csc.exe" /nologo /utf8output /codepage:65001 /platform:x64 /main:Host /r:System.Runtime.dll /optimize+ /target:winexe /win32icon:LumaSnap.ico /out:LumaSnap.exe /r:System.Runtime.WindowsRuntime.dll /r:System.Runtime.InteropServices.WindowsRuntime.dll $refs *.cs
 if($LASTEXITCODE){throw 'Build failed'}
} finally { Pop-Location }
