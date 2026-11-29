<#
.SYNOPSIS
  Register (or remove) the dlwithit:// URL scheme for the current user.

.DESCRIPTION
  The installer and the app itself normally do this. Use the script to test the
  browser extensions' wake link against a dev build, or to clean up.
  Writes only under HKCU\Software\Classes\dlwithit; no admin rights needed.

.EXAMPLE
  .\register-protocol.ps1 -Exe "C:\src\dlwithit\windows\dlwithit.App\bin\x64\Debug\net8.0-windows10.0.19041.0\win-x64\dlwithit.exe"

.EXAMPLE
  .\register-protocol.ps1 -Remove
#>
param(
    [string]$Exe,
    [switch]$Remove
)

$key = 'HKCU:\Software\Classes\dlwithit'

if ($Remove) {
    if (Test-Path $key) { Remove-Item -Path $key -Recurse -Force }
    Write-Host 'Removed dlwithit:// for this user.'
    return
}

if (-not $Exe -or -not (Test-Path $Exe)) {
    Write-Error 'Pass -Exe with the full path to dlwithit.exe.'
    exit 1
}
$Exe = (Resolve-Path $Exe).Path

New-Item -Path $key -Force | Out-Null
Set-ItemProperty -Path $key -Name '(default)' -Value 'URL:dlwithit'
Set-ItemProperty -Path $key -Name 'URL Protocol' -Value ''
New-Item -Path "$key\DefaultIcon" -Force | Out-Null
Set-ItemProperty -Path "$key\DefaultIcon" -Name '(default)' -Value "`"$Exe`",0"
New-Item -Path "$key\shell\open\command" -Force | Out-Null
Set-ItemProperty -Path "$key\shell\open\command" -Name '(default)' -Value "`"$Exe`" `"%1`""

Write-Host "dlwithit:// now opens $Exe"
Write-Host 'Test it: Start-Process "dlwithit://wake"'
