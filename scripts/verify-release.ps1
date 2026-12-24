param([string]$PreviousApk)
. "$PSScriptRoot\env.ps1"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$artifacts=Join-Path $ProjectRoot 'artifacts'
New-Item -ItemType Directory -Force -Path "$artifacts\tests" | Out-Null
function Get-EntryHash($entry){
    if(!$entry){throw 'Missing archive entry'}
    $stream=$entry.Open();$sha=[Security.Cryptography.SHA256]::Create()
    try{([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose();$stream.Dispose()}
}
$windowsName='LinkMic-Windows-0.3.9-win-x64.zip'
$androidName='LinkMic-Android-0.2.5-debug.apk'
$bundle=[IO.Compression.ZipFile]::OpenRead((Join-Path $artifacts $windowsName))
$apk=[IO.Compression.ZipFile]::OpenRead((Join-Path $artifacts $androidName))
try{
    $bad=@($bundle.Entries | Where-Object {$_.FullName -match '((^|/)(paired-devices\.dat|paired-computers\.enc|audio-settings\.json)(\.|$)|fixture|\.(pfx|keystore|pdb)$|test-results)'})
    if($bad.Count){throw 'Private, test, or debug files in release'}
    foreach($name in @('LinkMic.exe','LinkMic.dll','System.Windows.Forms.dll','System.Windows.Forms.Primitives.dll','coreclr.dll','rnnoise.dll','LICENSE.txt')){
        if((Get-EntryHash $bundle.GetEntry($name)) -ne (Get-FileHash -LiteralPath "$artifacts\windows-winforms\$name").Hash.ToLowerInvariant()){throw "Bundled file differs: $name"}
    }
    if($bundle.Entries | Where-Object {$_.Name -match '^(Microsoft\.UI\.Xaml\.dll|Avalonia\..*\.dll|libSkiaSharp\.dll|libHarfBuzzSharp\.dll|av_libglesv2\.dll)$'}){throw 'Unused UI framework files found in the Windows Forms package'}
    $provenance=Get-Content "$ProjectRoot\third-party\rnnoise\provenance.json" -Raw | ConvertFrom-Json
    if((Get-EntryHash $bundle.GetEntry('rnnoise.dll')) -ne $provenance.dllSha256){throw 'RNNoise provenance mismatch'}
    foreach($name in @('THIRD-PARTY-NOTICES.md','licenses/dotnet-runtime-LICENSE.txt','licenses/dotnet-runtime-NOTICES.txt','licenses/dotnet-desktop-LICENSE.txt','licenses/RNNoise-LICENSE.txt','licenses/RNNoise-provenance.json','licenses/Apache-2.0.txt')){if(!$bundle.GetEntry($name)){throw "Missing notice: $name"}}
    $rootLicense=(Get-FileHash -LiteralPath "$ProjectRoot\LICENSE").Hash
    if((Get-EntryHash $bundle.GetEntry('LICENSE.txt')) -ne $rootLicense){throw 'Windows license differs from the root LICENSE'}
    # Only the exact APK reused from v0.3.7 carries the earlier MIT notice.
    $apkLicense=$rootLicense
    if((Get-FileHash -LiteralPath (Join-Path $artifacts $androidName)).Hash -eq '040a91b6a6a11e616119e134c3b910869831de666509b7fc387fb11211c69c6e'){
        $apkLicense='13e4c345fa14d7d0ce7dc2cd3ac726b3c19f904f6004191155e3dc3cf9baa151'
    }
    if((Get-EntryHash $apk.GetEntry('assets/LinkMic-LICENSE.txt')) -ne $apkLicense){throw 'Unexpected Android license'}
    foreach($name in @('assets/THIRD-PARTY-NOTICES.txt','assets/Apache-2.0.txt')){if(!$apk.GetEntry($name)){throw "Missing Android notice: $name"}}
    $signer="$env:ANDROID_HOME\build-tools\35.0.0\apksigner.bat"
    $new=@(& $signer verify --print-certs (Join-Path $artifacts $androidName))
    if($LASTEXITCODE -ne 0){throw 'APK signature invalid'}
    $sameCertificate=$null
    if($PreviousApk){
        $old=@(& $signer verify --print-certs $PreviousApk)
        if($LASTEXITCODE -ne 0){throw 'Previous APK signature invalid'}
        $oldCert=@($old | Where-Object {$_ -match 'certificate SHA-256 digest:'})
        $newCert=@($new | Where-Object {$_ -match 'certificate SHA-256 digest:'})
        if($oldCert.Count -ne 1 -or $newCert.Count -ne 1 -or $oldCert[0] -ne $newCert[0]){throw 'APK update certificate changed'}
        $sameCertificate=$true
    }
    $checks=@(Get-Content -LiteralPath (Join-Path $artifacts 'SHA256SUMS.txt'))
    $expected=@($windowsName,$androidName)
    $hashes=@{}
    foreach($line in $checks){
        if($line -notmatch '^([a-f0-9]{64})  (.+)$'){throw 'Invalid SHA256SUMS.txt entry'}
        $hash,$name=$Matches[1],$Matches[2]
        if($name -notin $expected -or $hashes.ContainsKey($name)){throw "Unexpected or duplicate checksum entry: $name"}
        $hashes[$name]=$hash
    }
    foreach($name in $expected){
        if(!$hashes.ContainsKey($name)){throw "Missing checksum entry: $name"}
        if((Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $artifacts $name)).Hash -ne $hashes[$name]){throw "Checksum mismatch: $name"}
    }
    $report=[ordered]@{passed=$true;windowsVersion='0.3.9';androidVersion='0.2.5';bundledFilesMatch=$true;androidSignatureVerified=$true;sameAndroidUpdateCertificate=$sameCertificate;licensesIncluded=$true;noPrivatePairingStateBundled=$true;checksumsVerified=$checks.Count;hardwareRetestCompleted=$false}
    $report | ConvertTo-Json | Set-Content "$artifacts\tests\public-release-verification.json"
    $report | ConvertTo-Json
}finally{$bundle.Dispose();$apk.Dispose()}
