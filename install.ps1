<#
Installs sharpfactory, The Sharp Factory's command line, from the newest release on GitHub (Windows).

    irm https://raw.githubusercontent.com/TheSharpFactory/SharpFactory/main/install.ps1 | iex

    & ([scriptblock]::Create((irm https://raw.githubusercontent.com/TheSharpFactory/SharpFactory/main/install.ps1))) -Lightweight

-Lightweight   the light download (about 4 MB instead of about 34 MB): it needs .NET 10 or later installed
-Dir <folder>  where to install it (default: %LOCALAPPDATA%\Programs\sharpfactory)
-NoPath        do not add that folder to your PATH

The download must match the release's SHA256SUMS.txt, and that file must be signed with The Sharp Factory's key.
Later, "sharpfactory self-update" installs the next release of the same kind: a light copy stays light.
#>
param(
    [switch]$Lightweight,
    [string]$Dir = (Join-Path $env:LOCALAPPDATA 'Programs\sharpfactory'),
    [switch]$NoPath
)

# everything runs in a scope of its own: "irm ... | iex" runs a script in the caller's session, which would keep
# its settings (ErrorActionPreference) and variables
& {
    $ErrorActionPreference = 'Stop'
    # Invoke-WebRequest's progress bar makes downloads slow in Windows PowerShell
    $ProgressPreference = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    # The Sharp Factory's public key (App/SF.App/Packaging/update-signing-key.pem): the release workflow signs
    # SHA256SUMS.txt with its private key
    $releaseKey = @'
-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEM6hrvae5raP9mMxB2pejsiDhW6s3
QvBi+fqosFaaJq/KLLJQTmIeHZLHYWy2g9d1tIiTS8nbWjmjwC9jxyXb9Q==
-----END PUBLIC KEY-----
'@

    function Get-P256PublicBlob([string]$pem) {
        # a P-256 public key (SubjectPublicKeyInfo) ends with the point 04 | X | Y; CNG takes "ECS1", the key size, X, Y
        $body = ($pem -split "`n" | Where-Object { $_ -and -not $_.StartsWith('-----') }) -join ''
        $der = [Convert]::FromBase64String($body.Trim())
        $point = $der[($der.Length - 64)..($der.Length - 1)]
        $blob = New-Object byte[] 72
        [BitConverter]::GetBytes([uint32]0x31534345).CopyTo($blob, 0)
        [BitConverter]::GetBytes([uint32]32).CopyTo($blob, 4)
        [byte[]]$point | ForEach-Object -Begin { $i = 8 } -Process { $blob[$i] = $_; $i++ }
        return $blob
    }

    function ConvertFrom-DerSignature([byte[]]$der) {
        # openssl writes SEQUENCE { INTEGER r, INTEGER s }; CNG wants r and s as 32 bytes each
        $result = New-Object byte[] 64
        $offset = 2
        if ($der[1] -band 0x80) { $offset = 2 + ($der[1] -band 0x7f) }
        for ($part = 0; $part -lt 2; $part++) {
            if ($der[$offset] -ne 0x02) { throw 'The signature of SHA256SUMS.txt cannot be read.' }
            $length = $der[$offset + 1]
            $value = $der[($offset + 2)..($offset + 1 + $length)]
            while ($value.Length -gt 32 -and $value[0] -eq 0) { $value = $value[1..($value.Length - 1)] }
            if ($value.Length -gt 32) { throw 'The signature of SHA256SUMS.txt cannot be read.' }
            [Array]::Copy([byte[]]$value, 0, $result, $part * 32 + (32 - $value.Length), $value.Length)
            $offset += 2 + $length
        }
        return $result
    }

    function Test-ReleaseSignature([byte[]]$data, [byte[]]$signature) {
        $key = [System.Security.Cryptography.CngKey]::Import((Get-P256PublicBlob $releaseKey), [System.Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob)
        $ecdsa = New-Object System.Security.Cryptography.ECDsaCng($key)
        try {
            $ecdsa.HashAlgorithm = [System.Security.Cryptography.CngAlgorithm]::Sha256
            return $ecdsa.VerifyData($data, (ConvertFrom-DerSignature $signature))
        }
        finally {
            $ecdsa.Dispose()
            $key.Dispose()
        }
    }

    if ($PSVersionTable.Platform -eq 'Unix') {
        throw 'This script is for Windows; on Linux and macOS run install.sh.'
    }

    $architecture = $env:PROCESSOR_ARCHITECTURE
    if ($env:PROCESSOR_ARCHITEW6432) { $architecture = $env:PROCESSOR_ARCHITEW6432 }
    switch ($architecture) {
        'AMD64' { $rid = 'win-x64' }
        'ARM64' { $rid = 'win-arm64' }
        default { throw "There is no download for $architecture processors." }
    }

    if ($Lightweight) {
        $name = "sharpfactory-cli-light-$rid.zip"
        $runtimes = ''
        if (Get-Command dotnet -ErrorAction SilentlyContinue) { $runtimes = (& dotnet --list-runtimes 2>$null) -join "`n" }
        if ($runtimes -notmatch '(?m)^Microsoft\.NETCore\.App (1\d|[2-9]\d)\.') {
            Write-Warning '.NET 10 or later was not found (dotnet --list-runtimes); the light sharpfactory needs it to start.'
        }
    }
    else {
        $name = "sharpfactory-cli-$rid.zip"
    }

    # github.com/.../releases/latest redirects to .../releases/tag/<tag> (GitHub's API would allow 60 calls an hour)
    $request = [System.Net.WebRequest]::Create('https://github.com/TheSharpFactory/SharpFactory/releases/latest')
    $request.Method = 'HEAD'
    $response = $request.GetResponse()
    try { $tag = $response.ResponseUri.Segments[-1] }
    finally { $response.Close() }
    if ($tag -notmatch '^v\d') { throw 'Could not find the newest release on GitHub.' }

    $temp = Join-Path ([IO.Path]::GetTempPath()) ('sharpfactory-install-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $temp | Out-Null
    try {
        Write-Host "Downloading $name ($tag)"
        $base = "https://github.com/TheSharpFactory/SharpFactory/releases/download/$tag"
        foreach ($file in @('SHA256SUMS.txt', 'SHA256SUMS.txt.sig', $name)) {
            Invoke-WebRequest -UseBasicParsing -Uri "$base/$file" -OutFile (Join-Path $temp $file)
        }

        $checksums = [IO.File]::ReadAllBytes((Join-Path $temp 'SHA256SUMS.txt'))
        $signature = [IO.File]::ReadAllBytes((Join-Path $temp 'SHA256SUMS.txt.sig'))
        if (-not (Test-ReleaseSignature $checksums $signature)) {
            throw 'SHA256SUMS.txt is not signed by The Sharp Factory; nothing was installed.'
        }

        $expected = $null
        foreach ($line in ([Text.Encoding]::UTF8.GetString($checksums) -split "`n")) {
            $parts = $line.Trim() -split '\s+', 2
            if ($parts.Length -eq 2 -and $parts[1].TrimStart('*') -ceq $name) { $expected = $parts[0] }
        }
        if (-not $expected) { throw "The release has no checksum for $name." }
        $actual = (Get-FileHash -Algorithm SHA256 -Path (Join-Path $temp $name)).Hash
        if ($actual -ne $expected) { throw "The download of $name is damaged (its SHA-256 does not match the release's); nothing was installed." }

        $package = Join-Path $temp 'package'
        Expand-Archive -Path (Join-Path $temp $name) -DestinationPath $package
        if (-not (Test-Path (Join-Path $package 'sharpfactory.exe'))) { throw 'The download has no sharpfactory.exe; nothing was installed.' }

        New-Item -ItemType Directory -Path $Dir -Force | Out-Null
        foreach ($entry in Get-ChildItem -Force -Path $package) {
            $target = Join-Path $Dir $entry.Name
            if (Test-Path $target) { Remove-Item -Recurse -Force -Path $target }
            Move-Item -Path $entry.FullName -Destination $target
        }
    }
    finally {
        Remove-Item -Recurse -Force -Path $temp -ErrorAction SilentlyContinue
    }

    Write-Host "Installed sharpfactory $($tag.TrimStart('v')) in $Dir"
    if (-not $NoPath) {
        $userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
        $folders = @()
        if ($userPath) { $folders = $userPath -split ';' | Where-Object { $_ } }
        if ($folders -notcontains $Dir) {
            [Environment]::SetEnvironmentVariable('Path', (($folders + $Dir) -join ';'), 'User')
            $env:Path = "$env:Path;$Dir"
            Write-Host "Added $Dir to your PATH: new terminals find sharpfactory."
        }
    }
}
