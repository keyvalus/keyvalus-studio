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
# Velopack's MSI writes its own Installed Apps entry (Uninstall\MSI:<packId>) next to the one the
# WiX bundle registers, so Windows would list the app twice. Hide it: the bundle's entry stays.
$view = Invoke-Com $db 'OpenView' @("INSERT INTO ``Registry`` (``Registry``, ``Root``, ``Key``, ``Name``, ``Value``, ``Component_``) VALUES ('ArpSystemComponent', -1, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\MSI:KeyvalusStudio', 'SystemComponent', '#1', 'ArpRegistration')")
[void](Invoke-Com $view 'Execute' @())
[void](Invoke-Com $view 'Close' @())
[void](Invoke-Com $db 'Commit' @())
[void][Runtime.InteropServices.Marshal]::ReleaseComObject($db)
[void][Runtime.InteropServices.Marshal]::ReleaseComObject($installer)
# Views hold the file open until they are collected; without this, wix build can't read the MSI yet.
$view = $db = $installer = $null
[GC]::Collect(); [GC]::WaitForPendingFinalizers()
$target
