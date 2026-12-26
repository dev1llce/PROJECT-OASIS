# PowerShell 7, Windows. Append only reviewed, runner-compatible packages.
# No network, installation, git operations or automatic key creation.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string[]]$Zip,
    [Parameter(Mandatory)][string[]]$Sha256,
    [Parameter(Mandatory)][string]$KeyFile,
    [string]$Catalog=(Join-Path $PSScriptRoot '../compatibility/vise-compatibility.json')
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if (!$IsWindows -or $PSVersionTable.PSVersion.Major -lt 7) { throw 'Requires PowerShell 7 on Windows.' }
if (!$Zip.Count -or $Zip.Count -ne $Sha256.Count) { throw 'Specify one reviewed SHA-256 per archive.' }
$utf=[Text.UTF8Encoding]::new($false,$true)
$source=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../desktop/OasisUpdates.cs'))
$pin=[regex]::Match($source,'const string PublicKey="([^"]+)";').Groups[1].Value
$target=[IO.Path]::GetFullPath($Catalog)
if ([IO.Path]::GetFileName($target) -cne 'vise-compatibility.json') {throw 'Choose a vise-compatibility.json file.'}
$parent=[IO.Path]::GetDirectoryName($target)
if (!(Test-Path -LiteralPath $parent -PathType Container)) {throw 'Create the catalog directory first.'}
foreach ($item in @($parent,$KeyFile,$target)) {
    if ((Test-Path -LiteralPath $item) -and ((Get-Item -LiteralPath $item).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Linked files and folders are not supported.'
    }
}
$names=@('vise_core.dll','xinput1_4.dll','plugins/vise-vfs.asi','plugins/vise-textures.asi',
    'plugins/vise-menu.asi','profiles/1.0.2.1.json','profiles/natives.1.0.2.1.json','vise-bundle.json')
$csp=[Security.Cryptography.CspParameters]::new(24)
$csp.Flags=[Security.Cryptography.CspProviderFlags]::CreateEphemeralKey
$rsa=[Security.Cryptography.RSACryptoServiceProvider]::new($csp)
try {
    $rsa.ImportCspBlob([Convert]::FromBase64String($pin))
    if (!$rsa.PublicOnly -or $rsa.KeySize -ne 3072) {throw 'Invalid client key.'}
    $format='project-oasis/vise-compatibility/1'
    $data=[ordered]@{format=$format;sequence=0;platform='windows-x64';target_build='1.0.2.1';releases=[ordered]@{}}
    $exists=[IO.File]::Exists($target)
    if ($exists) {
        $previous=[IO.File]::ReadAllText($target,$utf) | ConvertFrom-Json -AsHashtable
        $bytes=[Convert]::FromBase64String($previous.payload)
        if (!$rsa.VerifyData($bytes,'SHA256',[Convert]::FromBase64String($previous.signature))) {throw 'Previous signature invalid.'}
        $data=$utf.GetString($bytes) | ConvertFrom-Json -AsHashtable
        if ($data.format -cne $format -or $data.platform -cne 'windows-x64' -or $data.target_build -cne '1.0.2.1' -or
            $data.sequence -lt 1 -or $data.sequence -ge [int]::MaxValue) { throw 'Not a compatible catalog.' }
    }
    for ($i=0;$i -lt $Zip.Count;$i++) {
        $file=[IO.File]::OpenRead((Resolve-Path -LiteralPath $Zip[$i]).Path)
        try {
            if ($file.Length -ge 64MB) {throw 'Archive exceeds desktop download limit.'}
            $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($file))
            if ($hash -ne $Sha256[$i]) {throw 'Check the official release digest.'}
            $file.Position=0
            $archive=[IO.Compression.ZipArchive]::new($file,[IO.Compression.ZipArchiveMode]::Read,$true)
            try {
                $entries=@($archive.Entries | Where-Object { $_.FullName -cmatch '^[^/]+/vise-bundle\.json$' })
                if ($entries.Count -ne 1 -or $entries[0].Length -gt 128KB) {throw 'Invalid bundle manifest.'}
                $reader=[IO.StreamReader]::new($entries[0].Open(),$utf)
                try {$meta=$reader.ReadToEnd() | ConvertFrom-Json -AsHashtable} finally {$reader.Dispose()}
                $v=$meta.version
                if ($v -cnotmatch '^[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}$' -or ([Version]$v).ToString(3) -cne $v -or
                    ($v -ne '0.9.0' -and [Version]$v -lt [Version]'1.0.1') -or
                    $meta.target_build -cne $data.target_build -or $meta.platform -cne $data.platform -or
                    $meta.entry_proxy -cne 'xinput1_4.dll' -or $meta.core_library -cne 'vise_core.dll') {throw 'Unsupported runner contract.'}
                if ($data.releases.Contains($v)) {throw "Already present: $v. Never replace an issued pin."}
                $pins=[ordered]@{}
                foreach ($name in $names) {
                    $path="VISE-Runner-Bundle-$v-windows-x64/$name"
                    $matchesForFile=@($archive.Entries | Where-Object { $_.FullName -eq $path })
                    if ($matchesForFile.Count -ne 1 -or $matchesForFile[0].FullName -cne $path -or
                        $matchesForFile[0].Length -le 0 -or $matchesForFile[0].Length -gt 32MB) {throw "Check $name"}
                    $stream=$matchesForFile[0].Open()
                    try {$pins[$name]=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))}
                    finally {$stream.Dispose()}
                }
                foreach ($old in $data.releases.Values) {
                    if ($old.files['vise_core.dll'] -ceq $pins['vise_core.dll']) {throw 'Ambiguous core identity.'}
                }
                $adapter=if ($v -ceq '0.9.0') {'runner-090'} else {'runner-1'}
                $data.releases[$v]=[ordered]@{adapter=$adapter;sha256=$hash;files=$pins}
            } finally {$archive.Dispose()}
        } finally {$file.Dispose()}
    }
    if ($data.releases.Count -gt 64) {throw 'Catalog is full.'}
    $data.sequence++
    $body=$utf.GetBytes(($data | ConvertTo-Json -Depth 8 -Compress))
    $protected=[IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $KeyFile).Path)
    $blob=[Security.Cryptography.ProtectedData]::Unprotect($protected,$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
    try {$rsa.ImportCspBlob($blob)} finally {[Array]::Clear($blob,0,$blob.Length)}
    if ($rsa.PublicOnly -or [Convert]::ToBase64String($rsa.ExportCspBlob($false)) -cne $pin) { throw 'Wrong signing identity.' }
    $sig=$rsa.SignData($body,'SHA256')
    if (!$rsa.VerifyData($body,'SHA256',$sig)) {throw 'Signature check failed.'}
    $result=[ordered]@{payload=[Convert]::ToBase64String($body);signature=[Convert]::ToBase64String($sig)} | ConvertTo-Json -Compress
    if ($result.Length -gt 192KB) {throw 'Catalog exceeds desktop limit.'}
    $tmp=Join-Path $parent ([Guid]::NewGuid().ToString('N')+'.tmp')
    try {
        [IO.File]::WriteAllText($tmp,$result,$utf)
        # Keep the rename on the same volume. PowerShell coerces a null backup
        # argument for File.Replace to an empty path on some .NET versions.
        [IO.File]::Move($tmp,$target,$exists)
    } finally {if ([IO.File]::Exists($tmp)) {[IO.File]::Delete($tmp)}}
    Write-Host "Validated and signed local sequence $($data.sequence) with $($data.releases.Count) entries. No upload."
} finally {$rsa.Dispose()}
