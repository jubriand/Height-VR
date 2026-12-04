param([switch]$Build)
$env:TEMP = "E:\tmp"; $env:TMP = "E:\tmp"
$u = "E:\Unity\Editor\6000.6.11f1\Editor\Unity.exe"
$p = "E:\Utilisateur\Documents\_phd\phase 2\VRStudyQuest"
$logs = "E:\Utilisateur\Documents\_phd\phase 2\logs"
function Run-Unity($method, $log) {
    $a = @("-batchmode", "-quit", "-force-d3d11", "-projectPath", "`"$p`"", "-buildTarget", "Android", "-executeMethod", $method, "-logFile", "`"$logs\$log`"")
    $proc = Start-Process -FilePath $u -ArgumentList $a -Wait -PassThru -NoNewWindow
    return $proc.ExitCode
}
"configure exit=" + (Run-Unity "QuestSetup.Configure" "configure.log")
Select-String -Path "$logs\configure.log" -Pattern "error CS|NeutralRoomBake\]" | % { $_.Line }
"preview exit=" + (Run-Unity "ScenePreview.Render" "preview.log")
"neutral exit=" + (Run-Unity "ScenePreview.RenderNeutral" "neutral.log")
if ($Build) {
    "build exit=" + (Run-Unity "QuestSetup.Build" "build.log")
    Select-String -Path "$logs\build.log" -Pattern "\[QuestSetup\] Build" | % { $_.Line }
}
