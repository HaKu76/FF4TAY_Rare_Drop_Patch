@echo off
setlocal EnableExtensions
title FF4 TAY Rare Drop Patch

set "GAME_EXE=%~dp0FF4A.exe"
if not exist "%GAME_EXE%" set "GAME_EXE=%~dp0..\FF4A.exe"

if not exist "%GAME_EXE%" (
    echo [ERROR] FF4A.exe was not found.
    echo Put this file in the game directory or its FF4TAY_Rare_Drop_Patch subdirectory.
    echo.
    pause
    exit /b 1
)

echo ==================================================
echo  FF4 TAY - 100 Percent Rare Item Drop Patch v1.0
echo ==================================================
echo.
echo Target: %GAME_EXE%
echo.
choice /C ARQ /N /M "[A] Apply  [R] Restore  [Q] Quit: "
if errorlevel 3 exit /b 0
if errorlevel 2 (
    set "PATCH_ACTION=RESTORE"
) else (
    set "PATCH_ACTION=APPLY"
)

echo.
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop';try{$path=$env:GAME_EXE;$offset=0x952CD;[byte[]]$original=@(0x0F,0x82,0x0A,0x01,0x00,0x00,0x68,0x00,0x01,0x00,0x00);[byte[]]$patched=@(0x90,0x90,0x90,0x90,0x90,0x90,0xE9,0x68,0x00,0x00,0x00);[byte[]]$before=@(0xFA,0x05,0x8B,0xCA,0xC1,0xE9,0x1F,0x03,0xCA,0x03,0xCF,0x83,0xC4,0x04,0x3B,0xCE);[byte[]]$after=@(0xE8,0x03,0x65,0xFC,0xFF,0x8B,0x4D,0xE0,0x8B,0xF0,0x69,0xC9,0xFF,0x00,0x00,0x00);function Test-Bytes([byte[]]$data,[int]$at,[byte[]]$expected){for($i=0;$i -lt $expected.Length;$i++){if($data[$at+$i] -ne $expected[$i]){return $false}};return $true};$stream=[IO.File]::Open($path,[IO.FileMode]::Open,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None);try{if($stream.Length -ne 2550784){throw 'Unsupported FF4A.exe file length.'};$data=New-Object byte[] ([int]$stream.Length);$total=0;while($total -lt $data.Length){$read=$stream.Read($data,$total,$data.Length-$total);if($read -eq 0){throw 'Unexpected end of FF4A.exe.'};$total+=$read};if($data[0] -ne 0x4D -or $data[1] -ne 0x5A){throw 'Invalid MZ executable.'};$pe=[BitConverter]::ToInt32($data,0x3C);if($pe -lt 0x40 -or $pe -gt ($data.Length-26)){throw 'Invalid PE header offset.'};if($data[$pe] -ne 0x50 -or $data[$pe+1] -ne 0x45 -or $data[$pe+2] -ne 0 -or $data[$pe+3] -ne 0){throw 'Invalid PE executable.'};if([BitConverter]::ToUInt16($data,$pe+4) -ne 0x014C -or [BitConverter]::ToUInt16($data,$pe+6) -ne 5 -or [BitConverter]::ToUInt32($data,$pe+8) -ne 0x553FA9C5 -or [BitConverter]::ToUInt16($data,$pe+24) -ne 0x010B){throw 'Unsupported FF4A.exe PE version.'};if(-not (Test-Bytes $data ($offset-16) $before) -or -not (Test-Bytes $data ($offset+11) $after)){throw 'Patch context does not match the supported Steam version.'};$isOriginal=Test-Bytes $data $offset $original;$isPatched=Test-Bytes $data $offset $patched;if(-not $isOriginal -and -not $isPatched){throw 'Unknown bytes at the patch location; no changes were made.'};$target=$null;$rollback=$null;$message=$null;if($env:PATCH_ACTION -eq 'APPLY'){if($isPatched){$message='[OK] Patch is already applied.'}else{$backup=$path+'.rare-drop.bak';if([IO.File]::Exists($backup)){$backupData=[IO.File]::ReadAllBytes($backup);if($backupData.Length -ne 2550784 -or -not (Test-Bytes $backupData ($offset-16) $before) -or -not (Test-Bytes $backupData $offset $original) -or -not (Test-Bytes $backupData ($offset+11) $after)){throw 'Existing .rare-drop.bak failed validation; move or rename it before applying.'}}else{$backupStream=$null;$backupCreated=$false;try{$backupStream=[IO.File]::Open($backup,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);$backupCreated=$true;$stream.Position=0;$stream.CopyTo($backupStream);$backupStream.Flush($true);if($backupStream.Length -ne $stream.Length){throw 'Incomplete backup write.'}}catch{if($null -ne $backupStream){$backupStream.Dispose();$backupStream=$null};if($backupCreated){try{[IO.File]::Delete($backup)}catch{}};throw}finally{if($null -ne $backupStream){$backupStream.Dispose()}};Write-Host ('[OK] Backup created: '+$backup)};$target=$patched;$rollback=$original;$message='[OK] Rare item drop patch applied.'}}else{if($isOriginal){$message='[OK] Patch is already restored.'}else{$target=$original;$rollback=$patched;$message='[OK] Rare item drop patch restored.'}};if($null -ne $target){try{$stream.Position=$offset;$stream.Write($target,0,$target.Length);$stream.Flush($true);$check=New-Object byte[] $target.Length;$stream.Position=$offset;$checkRead=0;while($checkRead -lt $check.Length){$read=$stream.Read($check,$checkRead,$check.Length-$checkRead);if($read -eq 0){throw 'Unexpected end during verification.'};$checkRead+=$read};if(-not (Test-Bytes $check 0 $target)){throw 'Post-write verification mismatch.'}}catch{try{$stream.Position=$offset;$stream.Write($rollback,0,$rollback.Length);$stream.Flush($true)}catch{throw 'Write verification and automatic rollback both failed.'};throw 'Write verification failed; the change was rolled back.'}};Write-Host $message -ForegroundColor Green}finally{$stream.Dispose()}}catch{Write-Host ('[ERROR] '+$_.Exception.Message) -ForegroundColor Red;exit 1}"

set "PATCH_EXIT=%ERRORLEVEL%"
echo.
if not "%PATCH_EXIT%"=="0" echo Close the game and verify that this is the supported Steam x86 version.
pause
exit /b %PATCH_EXIT%
