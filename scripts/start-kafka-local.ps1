# Local Windows demonstration only. Start in a dedicated PowerShell window and stop with Ctrl+C.
$ErrorActionPreference = 'Stop'
$kafkaHome = if ($env:KAFKA_HOME) { $env:KAFKA_HOME } else { Join-Path $env:LOCALAPPDATA 'ChubbAssessment\kafka_2.13-3.9.2' }
$java = if ($env:JAVA_HOME) { Join-Path $env:JAVA_HOME 'bin\java.exe' } elseif (Test-Path 'C:\Program Files\Android\Android Studio\jbr\bin\java.exe') { 'C:\Program Files\Android\Android Studio\jbr\bin\java.exe' } else { (Get-Command java -ErrorAction Stop).Source }
$classpath = Join-Path $kafkaHome 'libs\*'
$baseConfig = Join-Path $kafkaHome 'config\kraft\server.properties'
if (-not (Test-Path -LiteralPath $baseConfig)) { throw 'Kafka 3.9.2 was not found. Set KAFKA_HOME to its extracted directory.' }
$dataRoot = if ($env:CHUBB_KAFKA_DATA_DIR) { $env:CHUBB_KAFKA_DATA_DIR } else { Join-Path $env:LOCALAPPDATA 'ChubbAssessment\kafka-local' }
New-Item -ItemType Directory -Force -Path $dataRoot | Out-Null
$config = Join-Path $dataRoot 'server.properties'
if (-not (Test-Path -LiteralPath $config)) {
    $source = Get-Content -Raw -LiteralPath $baseConfig
    $logDir = (Join-Path $dataRoot 'data').Replace('\','/')
    $source = $source -replace '(?m)^controller.quorum.voters=.*$', 'controller.quorum.voters=1@127.0.0.1:9093' -replace '(?m)^listeners=.*$', 'listeners=PLAINTEXT://127.0.0.1:9092,CONTROLLER://127.0.0.1:9093' -replace '(?m)^advertised.listeners=.*$', 'advertised.listeners=PLAINTEXT://127.0.0.1:9092,CONTROLLER://127.0.0.1:9093' -replace '(?m)^log.dirs=.*$', "log.dirs=$logDir"
    $autoCreate = if ($env:CHUBB_KAFKA_AUTO_CREATE -eq 'false') { 'false' } else { 'true' }
    $source += "`noffsets.topic.num.partitions=1`ntransaction.state.log.num.partitions=1`nauto.create.topics.enable=$autoCreate`n"
    [IO.File]::WriteAllText($config, $source)
}
$logConfig = Join-Path $dataRoot 'log4j.properties'
if (-not (Test-Path -LiteralPath $logConfig)) {
    [IO.File]::WriteAllText($logConfig, "log4j.rootLogger=WARN, stdout`nlog4j.logger.kafka.server.KafkaRaftServer=INFO`nlog4j.appender.stdout=org.apache.log4j.ConsoleAppender`nlog4j.appender.stdout.layout=org.apache.log4j.PatternLayout`nlog4j.appender.stdout.layout.ConversionPattern=%d %-5p %c - %m%n`n")
}
$logUrl = 'file:' + $logConfig.Replace('\','/')
if (-not (Test-Path -LiteralPath (Join-Path $dataRoot 'data\meta.properties'))) {
    $clusterId = (& $java "-Dlog4j.configuration=$logUrl" -cp $classpath kafka.tools.StorageTool random-uuid | Select-Object -Last 1).Trim()
    if ($LASTEXITCODE -ne 0 -or -not $clusterId) { throw 'Could not generate a Kafka cluster ID.' }
    & $java "-Dlog4j.configuration=$logUrl" -cp $classpath kafka.tools.StorageTool format -t $clusterId -c $config
    if ($LASTEXITCODE -ne 0) { throw 'Could not initialize Kafka storage.' }
}
Write-Host 'Starting local Kafka on 127.0.0.1:9092. Keep this window open; stop it with Ctrl+C.'
& $java "-Dlog4j.configuration=$logUrl" -cp $classpath kafka.Kafka $config
if ($LASTEXITCODE -ne 0) { throw 'Kafka exited with an error. Review the output above.' }
