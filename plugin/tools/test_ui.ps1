# Test des contrôles de l'interface, sans SimHub ni pédalier : chaque contrôle change-t-il le bon réglage ?
#   powershell -STA -File tools\test_ui.ps1 -Out <dossier temporaire>
# Reprend la mise en place de render_ui.ps1 (tout ce qui précède son premier cas).
param([string]$Out, [int]$W = 1500, [int]$H = 900, [string]$Only = "")
$setup = [IO.File]::ReadAllText("$PSScriptRoot\render_ui.ps1", [Text.Encoding]::UTF8)
$setup = $setup.Substring(0, $setup.IndexOf("# 1. Aucun")) -replace '(?m)^param\(.*$', '' -replace '\$PSScriptRoot', "'$PSScriptRoot'"
. ([scriptblock]::Create($setup))

LinkState "Connected"; Set-Ctl "_lastState" ([Enum]::Parse((T "LinkState"), "Connected")); Adopt $cfg $false
Live 3 3420 5560 2277 512000 3380 2480
function Find($root, $type) {
    $l = New-Object Collections.ArrayList; $q = New-Object Collections.Queue; $q.Enqueue($root)
    while ($q.Count) { $x = $q.Dequeue(); if ($x -is $type) { [void]$l.Add($x) }
        foreach ($c in [System.Windows.LogicalTreeHelper]::GetChildren($x)) { if ($c -is [System.Windows.DependencyObject]) { $q.Enqueue($c) } } }
    , $l
}
function F($name) { $ctlType.GetField($name, $np).GetValue($ctl) }
function View([int]$s, [int]$p) { $x = $sections[$s].GetType().GetField("Pages").GetValue($sections[$s])[$p]; $x.GetType().GetField("View").GetValue($x) }
$script:bad = 0
function Check($what, $ok) { if ($ok) { "ok     $what" } else { $script:bad++; "ECHEC  $what" } }
$enter = { param($b) $e = New-Object System.Windows.Input.KeyEventArgs([System.Windows.Input.Keyboard]::PrimaryDevice, [System.Windows.PresentationSource]::FromVisual($b), 0, [System.Windows.Input.Key]::Enter); $e.RoutedEvent = [System.Windows.Input.Keyboard]::KeyDownEvent; $b.RaiseEvent($e) }
$click = { param($b) $b.RaiseEvent((New-Object System.Windows.RoutedEventArgs([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }

Check "à l'ouverture, rien de modifié" (-not (F "_unsaved"))
Go 0 2; Pump
$sl = Find (View 0 2) ([System.Windows.Controls.Slider])
$sl[0].Value = 5; $sl[1].Value = 4; $sl[2].Value = 20; $sl[3].Value = 9; $d = F "_draft"
Check "curseurs du frein, sans toucher l'accélérateur" ($d.Brk.Dzl -eq 500 -and $d.Brk.Dzh -eq 400 -and $d.Brk.Tau -eq 20 -and $d.Brk.Hys -eq 9 -and $d.Acc.Dzl -eq 300)
Check "modification signalée" (F "_unsaved")
$rb = Find (View 0 2) ([System.Windows.Controls.RadioButton])
$rb[2].IsChecked = $true; $rb[3].IsChecked = $true; $d = F "_draft"
Check "filtre médian 5, 80 mesures/s" ($d.BrkMed -eq 5 -and $d.BrkSps -eq 80)
$cb = Find (View 0 2) ([System.Windows.Controls.ComboBox])
$cb[0].SelectedIndex = 1; $d = F "_draft"
Check "forme progressive" ($d.Brk.Curve[5] -eq 2500 -and $d.Acc.Curve[5] -eq 5000)
$d.Brk.Curve[5] = 4000; Call "ShowCurveShape" @(1)
Check "courbe déplacée à la main : Personnalisée" ($cb[0].SelectedItem -eq "Personnalisée")

Go 1 0; Pump
$tb = Find (View 1 0) ([System.Windows.Controls.TextBox])
Check "valeurs de calibration affichées" (($tb[3].Text -replace '\s', '') -eq "1087051")
$tb[3].Text = "2 000 000"; & $enter $tb[3]; $d = F "_draft"
Check "saisie avec des espaces" ($d.Brk.Max -eq 2000000)
$tb[0].Text = "9999"; & $enter $tb[0]; $d = F "_draft"
Check "saisie hors limites refusée et expliquée" ($d.Acc.Min -eq 3005 -and (F "_msg").Text -like "*entre*")

Go 1 2; $sw = F "_tareSwitch"
$sw.IsChecked = $false; & $click $sw; $d = F "_draft"
Check "zéro automatique désactivé" ($d.TareBand -eq 0 -and (F "_tareCard").Visibility -eq "Collapsed")
$sw.IsChecked = $true; & $click $sw; $d = F "_draft"
Check "zéro automatique réactivé" ($d.TareBand -eq 300 -and (F "_tareCard").Visibility -eq "Visible")

(F "_profileName").Text = "Essai"; Call "SaveProfile"
Check "profil enregistré" (Test-Path "$data\Profils\Essai.json")
$d = F "_draft"; $d.Brk.Tau = 77; $d.Brk.Max = 1500000
Call "ApplyProfileFile" @([string]"$data\Profils\Essai.json", "Essai"); $d = F "_draft"
Check "profil chargé, calibration gardée" ($d.Brk.Tau -eq 20 -and $d.Brk.Max -eq 1500000)
Check "liste des ports remplie" ((F "_portBox").SelectedItem -eq "Automatique")

Go 0 0; LinkState "Disconnected"; Call "OnTick"; Pump
Check "débranché : la page laisse place à un message" ((View 0 0).Visibility -eq "Collapsed" -and (F "_saveLine").Visibility -eq "Collapsed" -and $sections[0].GetType().GetField("Empty").GetValue($sections[0]).Text -like "Aucun*")
$win.Close()
if ($bad) { "$bad échec(s)"; exit 1 } else { "Tout est bon" }
