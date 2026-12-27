$ErrorActionPreference="Stop"
Push-Location $PSScriptRoot
try {
    & dotnet publish Studio.csproj -c Release -r win-x86 -o output
    if($LASTEXITCODE){throw "Publish failed."}
    $test=Start-Process -FilePath (Resolve-Path output\MultiSeat.exe).Path -WindowStyle Hidden -ArgumentList --check -PassThru -Wait
    if($test.ExitCode -ne 0){throw "MultiSeat checks failed ($($test.ExitCode))."}
    $stress=Start-Process -FilePath (Resolve-Path output\MultiSeat.exe).Path -WindowStyle Hidden -ArgumentList --stress -PassThru -Wait
    if($stress.ExitCode -ne 0){throw "MultiSeat stress checks failed ($($stress.ExitCode))."}
    Write-Output "MultiSeat standard and stress checks passed."
    foreach($name in @("Readme.txt","Checks.txt","Lucide-LICENSE.txt","LICENSE","Runtime-LICENSE.txt","WindowsDesktop-LICENSE.txt","THIRD-PARTY-NOTICES.txt")){
        if(Test-Path -LiteralPath $name){Copy-Item -LiteralPath $name -Destination output -Force}
    }
    if(Get-Command wix -ErrorAction SilentlyContinue){
        foreach($extension in "WixToolset.UI.wixext","WixToolset.Util.wixext"){
            & wix extension add "$extension/5.0.2"
            if($LASTEXITCODE){throw "Could not prepare the WiX installer extensions."}
        }
        & wix build Installer.wxs -arch x64 -ext WixToolset.UI.wixext -ext WixToolset.Util.wixext -d "License=$PSScriptRoot\License.rtf" -d "Mark=$PSScriptRoot\Mark.ico" -d "Files=$PSScriptRoot\output" -pdbtype none -o MultiSeat.msi
        if($LASTEXITCODE){throw "Installer build failed."}
        [xml]$authoring=Get-Content -LiteralPath Installer.wxs -Raw
        if($authoring.SelectNodes("//*[local-name()='Shortcut' and @Icon='MultiSeat.ico']").Count -ne 3 -or
           $authoring.SelectNodes("//*[local-name()='Property' and @Id='ARPPRODUCTICON' and @Value='MultiSeat.ico']").Count -ne 1){
            throw "Check the Start menu, Desktop and Installed Apps icons."
        }
    }else{Write-Output "Optional MSI build needs WiX 5.0.2 on PATH."}
} finally {Pop-Location}
