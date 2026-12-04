$env:TEMP = "E:\tmp"; $env:TMP = "E:\tmp"
$u = "E:\Unity\Editor\6000.6.11f1\Editor\Unity.exe"
$p = "E:\Utilisateur\Documents\_phd\phase 2\VRStudyQuest"
$log = "E:\Utilisateur\Documents\_phd\phase 2\logs\preview.log"
$a = @("-batchmode", "-quit", "-force-d3d11", "-projectPath", "`"$p`"", "-buildTarget", "Android", "-executeMethod", "ScenePreview.Render", "-logFile", "`"$log`"")
$proc = Start-Process -FilePath $u -ArgumentList $a -Wait -PassThru -NoNewWindow
"preview exit=" + $proc.ExitCode
Select-String -Path $log -Pattern "error CS|Exception|ScenePreview\]" | Select-Object -First 15 | % { $_.Line }
