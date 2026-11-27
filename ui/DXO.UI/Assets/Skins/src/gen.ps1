# Builds controller drawings as named vector parts.
# Each <key>.parts.ps1 calls the helpers below; this script writes
#   Assets\Skins\<key>.json  (what the app draws, one shape per part)
#   src\out\<key>.svg        (the same parts, for checking against a photo; not shipped)
param([string[]]$keys = @("dualsense"), [switch]$NoApp)
$ErrorActionPreference = "Stop"
$here = Split-Path $MyInvocation.MyCommand.Path
$skins = Split-Path $here   # Assets\Skins
$inv = [Globalization.CultureInfo]::InvariantCulture
function F([double]$v) { [Math]::Round($v, 1).ToString($inv) }

function Circ($cx, $cy, $r) { "M$(F($cx-$r)) $(F $cy)A$(F $r) $(F $r) 0 1 0 $(F($cx+$r)) $(F $cy)A$(F $r) $(F $r) 0 1 0 $(F($cx-$r)) $(F $cy)Z" }
function RRect($cx, $cy, $w, $h, $r) {
  $x = $cx - $w/2; $y = $cy - $h/2; $r = [Math]::Min($r, [Math]::Min($w, $h)/2)
  "M$(F($x+$r)) $(F $y)H$(F($x+$w-$r))A$(F $r) $(F $r) 0 0 1 $(F($x+$w)) $(F($y+$r))V$(F($y+$h-$r))A$(F $r) $(F $r) 0 0 1 $(F($x+$w-$r)) $(F($y+$h))H$(F($x+$r))A$(F $r) $(F $r) 0 0 1 $(F $x) $(F($y+$h-$r))V$(F($y+$r))A$(F $r) $(F $r) 0 0 1 $(F($x+$r)) $(F $y)Z"
}

$script:parts = New-Object System.Collections.ArrayList
# role: outline | detail | button | glyph | stick | trigger | text
# id: engine zone for buttons (btn_south, dpad_up, shoulder_l, stick_l, trigger_l, touchpad, btn_home...);
#     "<zone>.glyph" / "<zone>.x" parts change with their zone.
function P($id, $role, $d, $w = 2.5, $extra = @{}) {
  $p = [ordered]@{ id = $id; role = $role; d = $d; w = $w }
  foreach ($k in $extra.Keys) { $p[$k] = $extra[$k] }
  [void]$script:parts.Add($p)
}
function T($id, $text, $x, $y, $size, $weight = 700) {
  [void]$script:parts.Add([ordered]@{ id = $id; role = "text"; text = $text; x = $x; y = $y; size = $size; weight = $weight })
}

foreach ($key in $keys) {
  $script:parts.Clear()
  $script:name = $key
  . (Join-Path $here "$key.parts.ps1")

  $doc = [ordered]@{ version = 2; name = $script:name; width = 1600; height = 1100; parts = @($script:parts) }
  if (-not $NoApp) {
    $json = $doc | ConvertTo-Json -Depth 6 -Compress
    [IO.File]::WriteAllText("$skins\$key.json", $json + "`n", (New-Object Text.UTF8Encoding $false))
  }

  # preview SVG: outline/detail/button strokes, text, stick caps at rest
  $sb = New-Object Text.StringBuilder
  [void]$sb.Append('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1600 1100" fill="none" stroke="#EEEEF2" stroke-linecap="round" stroke-linejoin="round">')
  foreach ($p in $script:parts) {
    if ($p.role -eq "text") {
      [void]$sb.Append("<text x=`"$($p.x)`" y=`"$($p.y)`" fill=`"#EEEEF2`" stroke=`"none`" font-family=`"Segoe UI, sans-serif`" font-weight=`"$($p.weight)`" font-size=`"$($p.size)`" text-anchor=`"middle`" letter-spacing=`"2`">$($p.text)</text>")
      continue
    }
    $tr = if ($p.Contains("rot")) { " transform=`"rotate($($p.rot[0]) $($p.rot[1]) $($p.rot[2]))`"" } else { "" }
    $dash = if ($p.Contains("dash")) { " stroke-dasharray=`"$($p.dash)`"" } else { "" }
    $fill = if ($p.Contains("fill")) { " fill=`"#EEEEF2`" stroke=`"none`"" } else { "" }
    [void]$sb.Append("<path id=`"$($p.id)`" d=`"$($p.d)`" stroke-width=`"$($p.w)`"$tr$dash$fill/>")
  }
  [void]$sb.Append('</svg>')
  New-Item -ItemType Directory -Force (Join-Path $here "out") | Out-Null
  [IO.File]::WriteAllText((Join-Path $here "out\$key.svg"), $sb.ToString(), (New-Object Text.UTF8Encoding $false))
  "$key : $($script:parts.Count) parts"
}
