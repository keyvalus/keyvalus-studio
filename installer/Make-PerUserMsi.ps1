# Copies the Velopack MSI and removes ALLUSERS and MSIINSTALLPERUSER, so the copy always installs
# for the current user. The WiX bundle (Bundle.wxs) needs a package that is plainly per-user or
# per-machine; with ALLUSERS=2 it would assume per-machine and ask for administrator rights.
param(
    [string]$Source = 'Releases\KeyvalusStudio-win.msi',
    [string]$Target = 'Releases\KeyvalusStudio-peruser.msi'
)
$ErrorActionPreference = 'Stop'

Copy-Item $Source $Target -Force
$target = (Resolve-Path $Target).Path

$installer = New-Object -ComObject WindowsInstaller.Installer
function Invoke-Com($o, $name, [object[]]$a) { $o.GetType().InvokeMember($name, 'InvokeMethod', $null, $o, $a) }

$db = Invoke-Com $installer 'OpenDatabase' @($target, [int]1)   # 1 = transact
foreach ($p in 'ALLUSERS', 'MSIINSTALLPERUSER') {
    $view = Invoke-Com $db 'OpenView' @("DELETE FROM ``Property`` WHERE ``Property``='$p'")
    [void](Invoke-Com $view 'Execute' @())
    [void](Invoke-Com $view 'Close' @())
}
[void](Invoke-Com $db 'Commit' @())
[void][Runtime.InteropServices.Marshal]::ReleaseComObject($db)
$target
