# Contrôle des sources par rapport au guide de design (SimHub-TeamPace\docs\GUIDE-DESIGN.md) :
# couleurs hors palette, tailles et arrondis hors échelle, tutoiement, « (s) », italique, emoji.
#   powershell -File tools\check_design.ps1
$root = Split-Path $PSScriptRoot -Parent
$palette = "Ui.cs", "Styles.xaml"
$sizes = "11", "12", "13", "14", "16", "18", "22"
$radii = "1.5", "3", "4", "8", "11", "13"
$n = 0
function Say($f, $i, $what, $l) { $script:n++; "{0}:{1}  {2}  {3}" -f $f, $i, $what, $l.Trim() }
foreach ($f in Get-ChildItem $root -File | Where-Object { $_.Extension -in ".cs", ".xaml" }) {
    $i = 0
    foreach ($l in [IO.File]::ReadAllLines($f.FullName, [Text.Encoding]::UTF8)) {
        $i++
        $code = $l -replace '(?<![:"])//.*', ''
        if ($palette -notcontains $f.Name -and ($code -match 'Color\.From|"#[0-9A-Fa-f]{6,8}"|Brushes\.(?!Transparent|White)')) { Say $f.Name $i "couleur" $l }
        foreach ($m in [regex]::Matches($code, 'FontSize"?\s*=?\s*(?:Value=)?"?(\d+(?:\.\d+)?)|Ui\.T\((?:[^()]|\([^()]*\))*?, (\d+)(?=[,)])')) {
            $v = $m.Groups[1].Value + $m.Groups[2].Value
            if ($v -and $sizes -notcontains $v) { Say $f.Name $i "taille $v" $l }
        }
        foreach ($m in [regex]::Matches($code, 'CornerRadius(?:\(|=")([\d.]+)')) { if ($radii -notcontains $m.Groups[1].Value) { Say $f.Name $i "arrondi" $l } }
        foreach ($m in [regex]::Matches($code, '"((?:[^"\\]|\\.)*)"')) {
            $t = $m.Groups[1].Value
            if ($t -cmatch '\w\(e?s\)') { Say $f.Name $i "pluriel" $l }
            if ($t -match '\b(tu|toi|ton|ta|tes)\b') { Say $f.Name $i "tutoiement" $l }
            if ($t -match '[\u2714\u2B06\u2B07\u2705]|\uD83C|\uD83D') { Say $f.Name $i "pictogramme" $l }
        }
        if ($code -match 'Italic') { Say $f.Name $i "italique" $l }
    }
}
"$n écart$(if ($n -gt 1) { 's' })"
