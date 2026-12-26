# Requires PowerShell 7 on the release maintainer's Windows account.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Installer)
$ErrorActionPreference="Stop"
[xml]$project=Get-Content -Raw -LiteralPath "$PSScriptRoot\Studio\Studio.csproj"
$version=($project.Project.PropertyGroup[0].Version -split '-')[0]
if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'Unexpected version'}
$msi=Get-Item -LiteralPath $Installer
if($msi.Name -cne "MultiSeat-$version-beta-x64.msi"){throw 'Name does not match the source version'}
$keyName='MultiSeat.Release.neezie1.v1'
if(![Security.Cryptography.CngKey]::Exists($keyName)){throw 'Release signing key missing from this Windows account'}
$key=[Security.Cryptography.CngKey]::Open($keyName)
$signer=[Security.Cryptography.ECDsaCng]::new($key)
try{
    $publicKey=[Convert]::ToBase64String($signer.ExportSubjectPublicKeyInfo())
    if(!(Get-Content -Raw -LiteralPath "$PSScriptRoot\Studio\Release.cs").Contains($publicKey)){throw 'Key mismatch'}
    $hash=(Get-FileHash -LiteralPath $msi.FullName -Algorithm SHA256).Hash
    $size=$msi.Length
    $message=[Text.Encoding]::UTF8.GetBytes("MultiSeat`n$version`n$size`n$hash`n")
    $signature=$signer.SignData($message,[Security.Cryptography.HashAlgorithmName]::SHA256)
    if(!$signer.VerifyData($message,$signature,[Security.Cryptography.HashAlgorithmName]::SHA256)){throw 'Signature check failed'}
    [ordered]@{Version=$version;Size=$size;Sha256=$hash;Signature=[Convert]::ToBase64String($signature)} |
      ConvertTo-Json | Set-Content -LiteralPath (Join-Path $msi.DirectoryName 'MultiSeat.json') -Encoding utf8NoBOM

    # Sign the uncompressed app in its own domain. Old clients still read MultiSeat.json.
    $exe=Get-Item -LiteralPath (Join-Path $msi.DirectoryName 'Portable\MultiSeat.exe')
    if(($exe.VersionInfo.ProductVersion -split '[-+]')[0] -ne $version){throw 'App version mismatch'}
    $outPath=Join-Path $msi.DirectoryName "MultiSeat-$version.update"
    $inputStream=[IO.File]::OpenRead($exe.FullName)
    try{
        $size=$inputStream.Length
        if($size -le 0 -or $size -gt 209715200){throw 'App outside client limits'}
        $hash=(Get-FileHash -InputStream $inputStream -Algorithm SHA256).Hash
        $inputStream.Position=0
        $message=[Text.Encoding]::UTF8.GetBytes("MultiSeat.App.v1`n$version`n$size`n$hash`n")
        $signature=$signer.SignData($message,[Security.Cryptography.HashAlgorithmName]::SHA256)
        $header=[ordered]@{Version=$version;Size=$size;Sha256=$hash;Signature=[Convert]::ToBase64String($signature)} | ConvertTo-Json -Compress
        $bytes=[Text.Encoding]::UTF8.GetBytes($header)
        $outputStream=[IO.File]::Create($outPath)
        try{
            $outputStream.Write([BitConverter]::GetBytes([int]$bytes.Length))
            $outputStream.Write($bytes)
            $gzip=[IO.Compression.GZipStream]::new($outputStream,[IO.Compression.CompressionLevel]::Optimal,$true)
            try{$inputStream.CopyTo($gzip)}finally{$gzip.Dispose()}
        }finally{$outputStream.Dispose()}
    }finally{$inputStream.Dispose()}
}finally{$signer.Dispose();$key.Dispose()}
