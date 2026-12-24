$ErrorActionPreference = "Stop"
$cat=New-Object -ComObject SAPI.SpObjectTokenCategory
$cat.SetId("HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech_OneCore\Voices",$false)
$voices=$cat.EnumerateTokens('Language=804','')
if ($voices.Count -lt 1) { throw 'No local voice' }
$voice=New-Object -ComObject SAPI.SpVoice
$voice.Voice=$voices.Item(0)
$voice.Voice.GetDescription()
$texts=@('本站正在进行模拟演练，请按照广播和工作人员的引导，有序前往开放出口。','已到达地面出口。请查看本次演练记录。','观察模式已开启。可以切换楼层，查看客流和拥堵位置。')
for ($i=0;$i -lt $texts.Count;$i++){
 $stream=New-Object -ComObject SAPI.SpFileStream
 $stream.Open((Join-Path (Get-Location) "Assets\EvacuationSim\Resources\Metro\Voice$i.wav"),3,$false)
 $voice.AudioOutputStream=$stream
 $voice.Speak($texts[$i],0)
 $stream.Close()
}

