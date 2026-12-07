$ErrorActionPreference = 'Stop'
$dir = Join-Path (Split-Path $PSScriptRoot -Parent) 'tools\editor-perf-fixtures'
New-Item -ItemType Directory -Force -Path $dir | Out-Null

$count = 40000

# XAML
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('<Activity mc:Ignorable="sap sap2010" x:Class="Perf.Workflow" xmlns="http://schemas.microsoft.com/netfx/2009/xaml/activities" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">')
[void]$sb.AppendLine('  <Sequence>')
for ($i=0; $i -lt $count; $i++) {
  [void]$sb.AppendLine('    <WriteLine Text="line ' + $i + '" />')
}
[void]$sb.AppendLine('  </Sequence>')
[void]$sb.AppendLine('</Activity>')
[System.IO.File]::WriteAllText((Join-Path $dir 'large_workflow.xaml'), $sb.ToString())

# C#
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('using System;')
[void]$sb.AppendLine('namespace Perf')
[void]$sb.AppendLine('{')
[void]$sb.AppendLine('    public class Generated')
[void]$sb.AppendLine('    {')
for ($i=0; $i -lt $count; $i++) {
  [void]$sb.AppendLine('        public void Method' + $i + '() { Console.WriteLine("' + $i + '"); }')
}
[void]$sb.AppendLine('    }')
[void]$sb.AppendLine('}')
[System.IO.File]::WriteAllText((Join-Path $dir 'large_code.cs'), $sb.ToString())

# JSON
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('{')
[void]$sb.AppendLine('  "items": [')
for ($i=0; $i -lt $count; $i++) {
  $comma = if ($i -lt $count - 1) { ',' } else { '' }
  [void]$sb.AppendLine('    { "id": ' + $i + ', "name": "item ' + $i + '", "value": ' + $i + ' }' + $comma)
}
[void]$sb.AppendLine('  ]')
[void]$sb.AppendLine('}')
[System.IO.File]::WriteAllText((Join-Path $dir 'large_data.json'), $sb.ToString())

# XML
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('<?xml version="1.0" encoding="utf-8"?>')
[void]$sb.AppendLine('<root>')
for ($i=0; $i -lt $count; $i++) {
  [void]$sb.AppendLine('  <item id="' + $i + '" name="item ' + $i + '" value="' + $i + '" />')
}
[void]$sb.AppendLine('</root>')
[System.IO.File]::WriteAllText((Join-Path $dir 'large_config.xml'), $sb.ToString())

Write-Output 'Generated:'
Get-ChildItem $dir | Select-Object Name, Length | Format-Table -AutoSize
