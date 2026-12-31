param(
    [string]$Unity,
    [switch]$TestPlayer
)
$ErrorActionPreference = 'Stop'
$version = '6000.3.26f1'
if (!$Unity) {
    $cached = [IO.Path]::GetFullPath("$PSScriptRoot\..\..\.unity-cache\$version\Editor\Unity.exe")
    $Unity = if (Test-Path -LiteralPath $cached) { $cached } else { "$env:ProgramFiles\Unity\Hub\Editor\$version\Editor\Unity.exe" }
}
if ((Get-Item -LiteralPath $Unity).VersionInfo.ProductVersion -notlike "$version*") {
    throw "Use the same Unity version as ChilloutVR ($version)."
}
$project = [IO.Path]::GetFullPath("$PSScriptRoot\..\obj\DitherTest-$version")
New-Item -ItemType Directory -Force "$project\Assets\Editor", "$project\ProjectSettings", "$project\Packages" | Out-Null
"m_EditorVersion: $version" | Set-Content "$project\ProjectSettings\ProjectVersion.txt"
'{"dependencies":{"com.unity.modules.vr":"1.0.0","com.unity.modules.xr":"1.0.0","com.unity.modules.assetbundle":"1.0.0"}}' | Set-Content "$project\Packages\manifest.json"
Copy-Item "$PSScriptRoot\*.shader","$PSScriptRoot\*.cginc" "$project\Assets"
Copy-Item "$PSScriptRoot\BuildDitheredLookalikes.cs.txt" "$project\Assets\Editor\BuildDitheredLookalikes.cs"
$arguments = "-batchmode -nographics -quit -projectPath `"$project`" -executeMethod BuildDitheredLookalikes.Build -logFile `"$project\build.log`""
if ($TestPlayer) {
    $arguments += ' -testDitheredLookalikes'
    Copy-Item "$PSScriptRoot\TestPlayer.cs.txt" "$project\Assets\TestPlayer.cs"
    # The Unity compiler uses C# 9 without the SDK project's implicit imports.
    foreach ($file in "Blend.cs", "SceneLighting.cs", "SurfaceFinish.cs") {
        $source = (Get-Content "$PSScriptRoot\..\$file" -Raw).Replace('namespace Astro.DitheredLookalikes;', 'namespace Astro.DitheredLookalikes {')
        "using System;`nusing System.Collections.Generic;`n$source`n}" | Set-Content "$project\Assets\$file"
    }
}
$process = Start-Process -FilePath $Unity -WindowStyle Hidden -Wait -PassThru -ArgumentList $arguments
if ($process.ExitCode -ne 0) { throw "Unity failed. See $project\build.log" }
if ($TestPlayer) {
    $process = Start-Process -FilePath "$project\Player\Test.exe" -WindowStyle Hidden -PassThru -ArgumentList "-batchmode -force-d3d11 -screen-fullscreen 0 -screen-width 320 -screen-height 240 -logFile `"$project\test.log`""
    if (!$process.WaitForExit(90000)) {
        $process.Kill()
        throw "Render test timed out. See $project\test.log"
    }
    if ($process.ExitCode -ne 0 -or
        !(Select-String 'DitheredLookalikes render test passed' "$project\test.log" -Quiet)) {
        throw "Render test failed. See $project\test.log"
    }
}
Copy-Item "$project\Output\ditheredlookalikes.bundle" $PSScriptRoot
