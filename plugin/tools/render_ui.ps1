# Rendu hors écran de la page du plugin (sans SimHub ni pédalier), un PNG par page et par cas limite.
# Le thème de SimHub est absent : listes, curseurs et champs sont ceux de Windows (clairs), c'est normal.
#   powershell -STA -File tools\render_ui.ps1 -Out <dossier> [-W 1500] [-H 900] [-Only course]
param([string]$Out, [int]$W = 1500, [int]$H = 900, [string]$Only = "")
$ErrorActionPreference = "Stop"
$simhub = if ($env:SIMHUB_INSTALL_PATH) { $env:SIMHUB_INSTALL_PATH.TrimEnd('\') } else { "F:\Program Files (x86)\SimHub" }
$root   = Split-Path $PSScriptRoot -Parent
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Xaml
foreach ($dll in "log4net", "SimHub.Logging", "GameReaderCommon", "Newtonsoft.Json", "SimHub.Plugins") {
    try { [void][Reflection.Assembly]::LoadFrom("$simhub\$dll.dll") } catch { }
}
$asm = [Reflection.Assembly]::LoadFrom("$root\bin\Release\User.PedalierDIY.dll")
$np  = [Reflection.BindingFlags]"NonPublic,Public,Instance"
$ns  = [Reflection.BindingFlags]"NonPublic,Public,Static"
function T($n) { $asm.GetType("User.PedalierDIY.$n") }
$data = Join-Path $Out "data"
Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $Out, "$data\Profils" | Out-Null

$plugin = [Activator]::CreateInstance((T "PedalierPlugin"))
$link   = [Activator]::CreateInstance((T "PedalLink"))
$plugin.GetType().GetField("Settings", $np).SetValue($plugin, [Activator]::CreateInstance((T "PedalierSettings")))
$plugin.GetType().GetField("Link", $np).SetValue($plugin, $link)
$plugin.GetType().GetField("DataDir", $np).SetValue($plugin, $data)

$lt = $link.GetType()
function LinkState($name) { $lt.GetField("_state", $np).SetValue($link, [Enum]::Parse((T "LinkState"), $name)) }
function Live([int]$flags, [int]$ar, [int]$ac, [int]$ao, [int]$br, [int]$bc, [int]$bo) {
    $d = [Activator]::CreateInstance((T "LiveData"))
    $d.Flags = $flags; $d.AccRaw = $ar; $d.AccCal = $ac; $d.AccOut = $ao; $d.BrkRaw = $br; $d.BrkCal = $bc; $d.BrkOut = $bo
    $link.Live = $d
}
$lt.GetProperty("PortName").SetValue($link, "COM7")
$lt.GetProperty("Firmware").SetValue($link, "1.0.0")
$link.WantConnected = $true

$cfg = [Activator]::CreateInstance((T "PedalConfig"))
foreach ($l in "P ACC MIN 3005","P ACC MAX 3705","P ACC DZL 300","P ACC DZH 300","P ACC TAU 4","P ACC HYS 8",
         "P ACC CURVE 0 1000 2000 3000 4000 5000 6000 7000 8000 9000 10000",
         "P BRK MIN 161051","P BRK MAX 1087051","P BRK DZL 200","P BRK DZH 100","P BRK TAU 10","P BRK HYS 4",
         "P BRK CURVE 0 2788 4472 5682 6628 7404 8062 8633 9138 9590 10000",
         "P BRK MED 3","P BRK SPS 320","P BRK TBAND 300","P BRK TMS 2000","P LIN 6 0 2350 4480 6420 8250 10000") { [void]$cfg.ApplyLine($l) }

$ctlType = T "PedalierControl"
$ctl = $ctlType.GetConstructors($np)[0].Invoke(@($plugin))
function Set-Ctl($name, $v) { $ctlType.GetField($name, $np).SetValue($ctl, $v) }
function Get-Ctl($name) { , $ctlType.GetField($name, $np).GetValue($ctl) }
function Call($name, [object[]]$a = @()) { [void]$ctlType.GetMethod($name, $np).Invoke($ctl, $a) }

$win = New-Object System.Windows.Window
$win.Width = $W; $win.Height = $H
$win.Background = New-Object System.Windows.Media.SolidColorBrush([System.Windows.Media.Color]::FromRgb(0x22, 0x23, 0x28))
$win.Foreground = [System.Windows.Media.Brushes]::White
$win.Content = $ctl
$win.WindowStyle = "None"; $win.ShowInTaskbar = $false; $win.ShowActivated = $false
$win.Left = -5000; $win.Top = 0
$win.Show()
(Get-Ctl "_diagTimer").Stop()

function Pump { $f = New-Object System.Windows.Threading.DispatcherFrame
    [System.Windows.Threading.Dispatcher]::CurrentDispatcher.BeginInvoke([System.Windows.Threading.DispatcherPriority]::Background, [System.Action]{ $f.Continue = $false }) | Out-Null
    [System.Windows.Threading.Dispatcher]::PushFrame($f) }
function Snap($name) {
    if ($Only -and $name -notlike "*$Only*") { return }
    for ($i = 0; $i -lt 6; $i++) { Pump; Start-Sleep -Milliseconds 60 }
    $rtb = New-Object System.Windows.Media.Imaging.RenderTargetBitmap([int]$win.ActualWidth, [int]$win.ActualHeight, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($win)
    $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($rtb))
    $fs = [IO.File]::Create((Join-Path $Out "$name.png")); $enc.Save($fs); $fs.Close()
    "saved $name"
}
$sections = Get-Ctl "_sections"
function Go([int]$s, [int]$p) {
    Call "ShowSection" @($s)
    $sec = $sections[$s]
    $pages = $sec.GetType().GetField("Pages").GetValue($sec)
    $pages[$p].GetType().GetField("Item").GetValue($pages[$p]).IsChecked = $true
}
function Adopt($c, [bool]$unsaved) { Call "Adopt" @($c, $unsaved) }

# 1. Aucun pédalier
$lt.GetProperty("LastError").SetValue($link, "Aucun pédalier trouvé. Branchez-le en USB.")
Go 0 0; Snap "00_sans_pedalier"
Go 2 0; Snap "01_connexion_sans_pedalier"
$lt.GetProperty("LastError").SetValue($link, $null)

# 2. Connecté, tout va bien
LinkState "Connected"
Set-Ctl "_lastState" ([Enum]::Parse((T "LinkState"), "Connected"))
Live 3 3420 5560 2277 512000 3380 2480
Adopt $cfg $false
Go 0 0; Snap "10_direct"
Go 0 3; Snap "13_profils_vide"
$json = [Newtonsoft.Json.JsonConvert]::SerializeObject($cfg)
foreach ($n in "Endurance", "GT3 sec", "Pluie", "Un nom de profil vraiment très long pour vérifier que le texte se coupe proprement sans pousser les boutons hors de la carte") { [IO.File]::WriteAllText("$data\Profils\$n.json", $json) }
(Get-Item "$data\Profils\Pluie.json").LastWriteTime = [DateTime]"2026-11-02 20:50"
(Get-Item "$data\Profils\GT3 sec.json").LastWriteTime = (Get-Date).AddHours(-3)
Call "RefreshProfiles"
Set-Ctl "_unsaved" $true; Call "UpdateButtons"
Go 0 1; Snap "11_accelerateur"
Go 0 2; Snap "12_frein"
Go 0 3; Snap "13_profils"
Go 1 0; Snap "20_course"
Go 1 1; Snap "21_linearisation"
Go 1 2; Snap "22_zero_auto"
Go 2 0; Snap "30_connexion"
Go 2 1; Call "ShowDiag" @("DIAG FW=1.0.0 CFG=1 SRC=EEPROM ACC_OK=1 AIMANT=OK AGC=207 MAG=2086 BURN=0 ACC_HZ=1007 ERR_ACC=0 BRK_OK=1 BRK_HZ=321 ERR_BRK=0 TARES=11 LIN_OK=1 UPTIME=3725"); Snap "31_etat"
Go 2 2; Snap "32_mises_a_jour"

# 3. Pannes et cas limites
$bad = $cfg.Clone(); $bad.TareBand = 0; $bad.Lin = [int[]](0, 1200, 900, 3000, 4000, 5000, 6000, 7000, 8000, 9000, 10000)
Adopt $bad $true
Live 10 3420 0 0 512000 3380 1384
Go 0 0; Snap "40_direct_panne"
Go 1 1; Snap "41_linearisation_invalide"
Go 1 2; Snap "42_zero_auto_coupe"
Go 2 1; (Get-Ctl "_measureTable").Visibility = "Visible"
Call "ShowDiag" @("DIAG FW=1.0.0 CFG=1 SRC=USINE ACC_OK=0 AIMANT=FAIBLE AGC=255 MAG=310 BURN=0 ACC_HZ=0 ERR_ACC=42 BRK_OK=1 BRK_HZ=80 ERR_BRK=1 TARES=0 LIN_OK=0 UPTIME=45"); Snap "43_etat_panne"

# 4. Mise à jour publiée (données inventées)
$rel = [Activator]::CreateInstance((T "ReleaseInfo"))
$rel.PluginVersion = [Version]"9.1.0"; $rel.FirmwareVersion = [Version]"9.0.1"; $rel.FirmwareAsset = "Pedalier-9.0.1.hex"
$rel.Tag = "v9.1.0"; $rel.Notes = "- Exemple de nouveauté du plugin`n- Exemple de correction du pédalier"
$rel.Assets.Add("User.PedalierDIY.dll", "x")
(T "Updater").GetProperty("Latest", $ns).SetValue($null, $rel)
Call "RefreshUpdateUi"
Go 2 2; Snap "50_mise_a_jour"
$win.Close()
