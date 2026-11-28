# Local Windows service launcher. Only processes started by this window are managed.
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run launch.cmd or start PowerShell with -STA.' }
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()
$script:root = $PSScriptRoot
$script:psExe = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$script:logDir = Join-Path $env:LOCALAPPDATA 'ChubbAssessment\launcher-logs'
New-Item -ItemType Directory -Force -Path $script:logDir | Out-Null
$script:services = @{}
$script:setupProcess = $null

function Label([string]$text, [int]$x, [int]$y, [int]$width, [int]$height, [int]$size = 10, [bool]$bold = $false) {
    $label = New-Object System.Windows.Forms.Label
    $label.Text = $text; $label.SetBounds($x, $y, $width, $height)
    $style = if ($bold) { [System.Drawing.FontStyle]::Bold } else { [System.Drawing.FontStyle]::Regular }
    $label.Font = New-Object System.Drawing.Font('Segoe UI', $size, $style)
    $label.ForeColor = [System.Drawing.Color]::FromArgb(33, 46, 72)
    return $label
}
function Button([string]$text, [int]$x, [int]$y, [int]$width, [int]$height) {
    $button = New-Object System.Windows.Forms.Button
    $button.Text = $text; $button.SetBounds($x, $y, $width, $height); $button.FlatStyle = 'Flat'
    $button.BackColor = [System.Drawing.Color]::White; $button.ForeColor = [System.Drawing.Color]::FromArgb(52, 71, 150)
    $button.FlatAppearance.BorderColor = [System.Drawing.Color]::FromArgb(213, 222, 235)
    return $button
}
function PortOpen([int]$port) {
    $client = New-Object System.Net.Sockets.TcpClient
    try { $wait = $client.BeginConnect('127.0.0.1', $port, $null, $null); $ok = $wait.AsyncWaitHandle.WaitOne(150, $false) -and $client.Connected; $wait.AsyncWaitHandle.Close(); return $ok }
    catch { return $false } finally { $client.Close() }
}
function Valid-Settings {
    if ($script:serverBox.Text -notmatch '^[A-Za-z0-9_.\\(),-]+$' -or $script:databaseBox.Text -notmatch '^[A-Za-z][A-Za-z0-9_]{0,60}$') {
        [System.Windows.Forms.MessageBox]::Show('Enter a valid SQL Server name and a database name using letters, numbers and underscores.','Check settings') | Out-Null; return $false
    }
    return $true
}
function Start-Setup([bool]$checkOnly) {
    if (-not (Valid-Settings)) { return }
    if ($script:setupProcess -and -not $script:setupProcess.HasExited) { [System.Windows.Forms.MessageBox]::Show('Close the existing setup window first.','Setup already open') | Out-Null; return }
    $args = @('-NoProfile','-NoExit','-ExecutionPolicy','Bypass','-File',('"'+(Join-Path $script:root 'setup.ps1')+'"'),'-SqlServer',$script:serverBox.Text,'-Database',$script:databaseBox.Text)
    if ($checkOnly) { $args += '-CheckOnly' } elseif ($script:seedCheck.Checked) { $args += '-SeedAdmins' }
    if ($script:kafkaCheck.Checked) { $args += '-EnableKafka' }
    # The interactive console must remain visible so the reviewer can read one-time passwords.
    $script:setupProcess = Start-Process -FilePath $script:psExe -ArgumentList $args -WindowStyle Normal -PassThru
}
function Start-Managed([string]$name) {
    if (-not (Valid-Settings)) { return }
    $service = $script:services[$name]
    if ($service.Process -and -not $service.Process.HasExited) { return }
    if (PortOpen $service.Port) { [System.Windows.Forms.MessageBox]::Show("Port $($service.Port) is already in use. This window will not stop or replace that process.",'Service already running') | Out-Null; return }
    $file = Join-Path $script:root $service.Script
    $args = @('-NoProfile','-ExecutionPolicy','Bypass','-File',('"'+$file+'"'))
    if ($name -eq 'API') { $args += @('-SqlServer',$script:serverBox.Text,'-Database',$script:databaseBox.Text); if ($script:kafkaCheck.Checked) { $args += '-EnableKafka' } }
    try {
        $service.Process = Start-Process -FilePath $script:psExe -ArgumentList $args -WindowStyle Hidden -PassThru -WorkingDirectory $script:root -RedirectStandardOutput $service.Log -RedirectStandardError $service.ErrorLog
        $service.Status.Text = 'Starting...'; $service.Status.ForeColor = [System.Drawing.Color]::FromArgb(174, 120, 29)
    } catch { [System.Windows.Forms.MessageBox]::Show("Could not start ${name}: $($_.Exception.Message)",'Startup error') | Out-Null }
}
function Stop-Managed([string]$name) {
    $service = $script:services[$name]
    if ($service.Process -and -not $service.Process.HasExited) {
        # Only the process tree created by this launcher is stopped.
        & "$env:SystemRoot\System32\taskkill.exe" /PID $service.Process.Id /T /F 2>$null | Out-Null
        if ($LASTEXITCODE -ne 0 -and -not $service.Process.HasExited) { [System.Windows.Forms.MessageBox]::Show("Could not stop $name. Check its process manually.",'Stop error') | Out-Null }
    }
    $service.Process = $null
}
function Show-Logs([string]$name) {
    $service = $script:services[$name]
    $path = if ((Test-Path -LiteralPath $service.ErrorLog) -and (Get-Item -LiteralPath $service.ErrorLog).Length -gt 0) { $service.ErrorLog } else { $service.Log }
    if (Test-Path -LiteralPath $path) { Start-Process -FilePath "$env:SystemRoot\System32\notepad.exe" -ArgumentList ('"'+$path+'"') -WindowStyle Normal }
    else { [System.Windows.Forms.MessageBox]::Show('No logs are available yet.','Service logs') | Out-Null }
}

$form = New-Object System.Windows.Forms.Form
$form.Text = 'Claims Workspace - Local Launcher'; $form.StartPosition = 'CenterScreen'; $form.ClientSize = New-Object System.Drawing.Size(900, 620)
$form.MinimumSize = New-Object System.Drawing.Size(916, 659); $form.BackColor = [System.Drawing.Color]::FromArgb(246, 248, 252)
$form.Font = New-Object System.Drawing.Font('Segoe UI', 10)
$form.Controls.Add((Label 'Claims Workspace' 30 20 500 38 20 $true))
$form.Controls.Add((Label 'Local setup and service controls' 32 60 650 25 10 $false))
$form.Controls.Add((Label 'SQL Server' 32 102 130 25 9 $true))
$script:serverBox = New-Object System.Windows.Forms.TextBox; $script:serverBox.SetBounds(32, 128, 330, 28); $script:serverBox.Text = 'localhost'; $form.Controls.Add($script:serverBox)
$form.Controls.Add((Label 'Database' 390 102 130 25 9 $true))
$script:databaseBox = New-Object System.Windows.Forms.TextBox; $script:databaseBox.SetBounds(390, 128, 260, 28); $script:databaseBox.Text = 'ChubbClaims'; $form.Controls.Add($script:databaseBox)
$script:kafkaCheck = New-Object System.Windows.Forms.CheckBox; $script:kafkaCheck.Text = 'Enable Kafka for the API'; $script:kafkaCheck.SetBounds(32, 170, 300, 25); $form.Controls.Add($script:kafkaCheck)
$script:seedCheck = New-Object System.Windows.Forms.CheckBox; $script:seedCheck.Text = 'Create missing admins in an existing database'; $script:seedCheck.SetBounds(350, 170, 440, 25); $form.Controls.Add($script:seedCheck)
$check = Button 'Check prerequisites' 32 210 170 38; $check.Add_Click({ Start-Setup $true }); $form.Controls.Add($check)
$setup = Button 'Run one-time setup' 215 210 170 38; $setup.Add_Click({ Start-Setup $false }); $form.Controls.Add($setup)
$form.Controls.Add((Label 'Setup opens a separate window. Save new admin passwords securely; they appear only once.' 32 255 825 40 9 $false))
$form.Controls.Add((Label 'Services' 32 305 200 30 14 $true))
$definitions = @(@('Kafka','scripts\start-kafka-local.ps1',9092,'Asynchronous notifications'), @('API','scripts\start-api.ps1',5080,'Claims backend'), @('Frontend','scripts\start-ui.ps1',4200,'Angular interface'))
for ($i=0; $i -lt $definitions.Count; $i++) {
    $d = $definitions[$i]; $y = 345 + $i * 64
    $form.Controls.Add((Label $d[0] 35 $y 140 24 11 $true))
    $form.Controls.Add((Label $d[3] 35 ($y+25) 210 22 9 $false))
    $status = Label 'Stopped' 290 ($y+10) 190 28 9 $true; $form.Controls.Add($status)
    $name = $d[0]
    $start = Button 'Start' 490 ($y+4) 90 34; $start.Add_Click({ param($sender,$eventArgs) Start-Managed $sender.Tag }); $start.Tag = $name; $form.Controls.Add($start)
    $stop = Button 'Stop' 590 ($y+4) 90 34; $stop.Add_Click({ param($sender,$eventArgs) Stop-Managed $sender.Tag }); $stop.Tag = $name; $form.Controls.Add($stop)
    $logs = Button 'Logs' 690 ($y+4) 90 34; $logs.Add_Click({ param($sender,$eventArgs) Show-Logs $sender.Tag }); $logs.Tag = $name; $form.Controls.Add($logs)
    $script:services[$name] = @{ Script=$d[1]; Port=[int]$d[2]; Process=$null; Status=$status; Log=(Join-Path $script:logDir "$name.log"); ErrorLog=(Join-Path $script:logDir "$name-error.log") }
}
$startAll = Button 'Start selected services' 32 548 190 38; $startAll.Add_Click({ if ($script:kafkaCheck.Checked) { Start-Managed 'Kafka' }; Start-Managed 'API'; Start-Managed 'Frontend' }); $form.Controls.Add($startAll)
$stopAll = Button 'Stop managed services' 235 548 190 38; $stopAll.Add_Click({ Stop-Managed 'Frontend'; Stop-Managed 'API'; Stop-Managed 'Kafka' }); $form.Controls.Add($stopAll)
$open = Button 'Open application' 438 548 170 38; $open.Add_Click({ Start-Process 'http://localhost:4200' }); $form.Controls.Add($open)
$timer = New-Object System.Windows.Forms.Timer; $timer.Interval = 1500
$timer.Add_Tick({ foreach ($name in @('Kafka','API','Frontend')) { $s = $script:services[$name]; $running = $s.Process -and -not $s.Process.HasExited; $listening = PortOpen $s.Port; if ($running -and $listening) { $s.Status.Text = 'Running'; $s.Status.ForeColor = [System.Drawing.Color]::FromArgb(34, 130, 91) } elseif ($running) { $s.Status.Text = 'Starting...'; $s.Status.ForeColor = [System.Drawing.Color]::FromArgb(174, 120, 29) } elseif ($listening) { $s.Status.Text = 'Port in use (external)'; $s.Status.ForeColor = [System.Drawing.Color]::FromArgb(73, 91, 131) } else { $s.Status.Text = 'Stopped'; $s.Status.ForeColor = [System.Drawing.Color]::FromArgb(123, 135, 153) } } })
$form.Add_Shown({ $timer.Start() })
$form.Add_FormClosing({ $timer.Stop(); Stop-Managed 'Frontend'; Stop-Managed 'API'; Stop-Managed 'Kafka' })
[void]$form.ShowDialog()
