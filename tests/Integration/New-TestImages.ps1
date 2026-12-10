param(
    [Parameter(Mandatory = $true)]
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'

New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null

$manifest = New-Object System.Collections.Generic.List[object]

function Get-Sha256([byte[]]$bytes) {
    return [System.BitConverter]::ToString([System.Security.Cryptography.SHA256]::HashData($bytes)).Replace('-', '')
}

function Invoke-DiskPart([string]$commands) {
    $scriptPath = Join-Path ([System.IO.Path]::GetTempPath()) ([System.IO.Path]::GetRandomFileName() + '.txt')
    Set-Content -Path $scriptPath -Value $commands -Encoding ascii
    $output = & diskpart.exe /s $scriptPath 2>&1 | ForEach-Object { "$_" }
    $exitCode = $LASTEXITCODE
    Remove-Item $scriptPath -Force
    $output | ForEach-Object { Write-Host $_ }
    if ($exitCode -ne 0 -or ($output -match 'DiskPart has encountered an error')) {
        throw "diskpart ist fehlgeschlagen (Exitcode $exitCode)."
    }
}

function Add-RandomFile([string]$root, [string]$relativePath, [int]$size, [string]$fileSystem, [bool]$deleted) {
    $path = Join-Path $root $relativePath
    $directory = Split-Path $path -Parent
    New-Item -ItemType Directory -Force -Path $directory | Out-Null
    $bytes = [System.Security.Cryptography.RandomNumberGenerator]::GetBytes($size)
    [System.IO.File]::WriteAllBytes($path, $bytes)
    $manifest.Add([pscustomobject]@{
        fs      = $fileSystem
        path    = '/' + $relativePath.Replace('\', '/')
        size    = $size
        sha256  = (Get-Sha256 $bytes)
        deleted = $deleted
    })
    return $path
}

& fsutil.exe behavior set DisableDeleteNotify 1 | ForEach-Object { Write-Host $_ }

foreach ($fileSystem in @('NTFS', 'FAT32', 'exFAT')) {
    $imagePath = Join-Path $OutputDirectory ("test-" + $fileSystem.ToLowerInvariant() + ".vhd")

    Invoke-DiskPart @"
create vdisk file="$imagePath" maximum=128 type=fixed
select vdisk file="$imagePath"
attach vdisk
create partition primary
format fs=$fileSystem quick label=DRTEST
assign
"@

    $volume = $null
    for ($attempt = 0; $attempt -lt 20 -and -not $volume; $attempt++) {
        Start-Sleep -Seconds 1
        $volume = Get-Volume | Where-Object { $_.FileSystemLabel -eq 'DRTEST' -and $_.DriveLetter } | Select-Object -First 1
    }
    if (-not $volume) {
        throw "Das Volume für $fileSystem wurde nicht eingebunden."
    }

    $root = "$($volume.DriveLetter):\"
    Write-Host "Befülle $root ($fileSystem)"

    Add-RandomFile $root 'KEEP1.bin' 300000 $fileSystem $false | Out-Null
    Add-RandomFile $root 'DOCS\inner.bin' 70000 $fileSystem $false | Out-Null
    Add-RandomFile $root 'tiny.bin' 100 $fileSystem $false | Out-Null

    $fragPath = Join-Path $root 'FRAG.bin'
    $fragContent = New-Object System.IO.MemoryStream
    for ($index = 1; $index -le 6; $index++) {
        $part = [System.Security.Cryptography.RandomNumberGenerator]::GetBytes(40000)
        $stream = [System.IO.File]::Open($fragPath, [System.IO.FileMode]::Append)
        $stream.Write($part, 0, $part.Length)
        $stream.Close()
        $fragContent.Write($part, 0, $part.Length)
        $fillPath = Join-Path $root "FILL$index.bin"
        [System.IO.File]::WriteAllBytes($fillPath, [System.Security.Cryptography.RandomNumberGenerator]::GetBytes(40000))
    }
    1..6 | ForEach-Object { Remove-Item (Join-Path $root "FILL$_.bin") -Force }

    $gone = Add-RandomFile $root 'GONE.bin' 200000 $fileSystem $true
    Remove-Item $gone -Force
    $manifest.Add([pscustomobject]@{
        fs      = $fileSystem
        path    = '/FRAG.bin'
        size    = [int]$fragContent.Length
        sha256  = (Get-Sha256 $fragContent.ToArray())
        deleted = $false
    })

    try {
        Write-VolumeCache -DriveLetter $volume.DriveLetter
    }
    catch {
        Start-Sleep -Seconds 3
    }

    Invoke-DiskPart @"
select vdisk file="$imagePath"
detach vdisk
"@
}

$manifest | ConvertTo-Json -Depth 4 | Set-Content -Path (Join-Path $OutputDirectory 'manifest.json') -Encoding utf8
Write-Host "Testabbilder erzeugt in $OutputDirectory"
Get-ChildItem $OutputDirectory | ForEach-Object { Write-Host ("{0}  {1:N0} Bytes" -f $_.Name, $_.Length) }
