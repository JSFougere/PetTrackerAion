param([string]$Version = '1.0.1', [switch]$Publish)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = Split-Path $PSScriptRoot -Parent
[xml]$props = Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props')
if ($Version -notmatch '^\d+\.\d+\.\d+$' -or [string]$props.Project.PropertyGroup.Version -ne $Version) { throw 'Release version does not match the source.' }
if ($Publish) {
    $dirty = & git -C $root status --porcelain=v1 --untracked-files=normal
    if ($LASTEXITCODE -ne 0 -or $dirty) { throw 'Publishing requires a clean source checkout.' }
}
$proof = Get-Content -LiteralPath (Join-Path $root 'package-verification.json') -Raw | ConvertFrom-Json
if ($proof.Version -ne $Version -or !$proof.SelfContained -or $proof.PublisherConfigured) { throw 'Unexpected release build identity.' }
$release = Join-Path $root 'release'
$setup = Join-Path $release "PetTrackerAion-$Version-Setup.exe"
$portable = Join-Path $release "PetTrackerAion-$Version-win-x64.zip"
if ([IO.Path]::GetFullPath($proof.Setup) -ne [IO.Path]::GetFullPath($setup) -or [IO.Path]::GetFullPath($proof.Portable) -ne [IO.Path]::GetFullPath($portable)) { throw 'A test build cannot be published as a normal release.' }
if ((Get-FileHash -LiteralPath $setup).Hash -ne $proof.SetupSHA256 -or (Get-FileHash -LiteralPath $portable).Hash -ne $proof.PortableSHA256) { throw 'Release files differ from their build receipt.' }
$runtime = [IO.Path]::GetFullPath($proof.Runtime)
$manifest = Get-Content -LiteralPath (Join-Path $runtime 'package.json') -Raw | ConvertFrom-Json -AsHashtable
if ((Get-ChildItem -LiteralPath $runtime -Recurse -File).Count -ne $manifest.Count + 1) { throw 'Unexpected files in the runtime.' }
foreach ($entry in $manifest.GetEnumerator()) {
    $path = [IO.Path]::GetFullPath((Join-Path $runtime $entry.Key))
    if (!$path.StartsWith($runtime + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or (Get-FileHash -LiteralPath $path).Hash -ne $entry.Value) { throw 'Runtime manifest validation failed.' }
}
$core = [IO.File]::ReadAllBytes((Join-Path $runtime 'PetTracker.Core.dll'))
$coreText = [Text.Encoding]::Unicode.GetString($core)
$coreShifted = [Text.Encoding]::Unicode.GetString($core, 1, $core.Length - 1)
if ($coreText.Contains('PetTrackerAion-Test') -or $coreShifted.Contains('PetTrackerAion-Test')) { throw 'The packaged product uses the test data directory.' }
if (!$coreText.Contains('PetTrackerAion') -and !$coreShifted.Contains('PetTrackerAion')) { throw 'Normal product identity not found in the packaged core.' }
$source = Join-Path $release "PetTrackerAion-$Version-source.zip"
& git -C $root archive --format=zip "--output=$source" HEAD
if ($LASTEXITCODE -ne 0) { throw 'Source archive failed.' }
$files = @($setup, $portable, $source)
$hashes = @{}
$lines = foreach ($file in $files) {
    $name = [IO.Path]::GetFileName($file)
    $hashes[$name] = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    $hashes[$name] + '  ' + $name
}
$sums = Join-Path $release 'SHA256SUMS.txt'
[IO.File]::WriteAllLines($sums, [string[]]$lines, [Text.UTF8Encoding]::new($false))
$files += $sums
$hashes['SHA256SUMS.txt'] = (Get-FileHash -LiteralPath $sums -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Output "Verified $($manifest.Count) runtime hashes and $($files.Count) release assets."
if (!$Publish) { return }
if ($env:GITHUB_REPOSITORY -ne 'JSFougere/PetTrackerAion' -or $env:GITHUB_REF -ne 'refs/heads/fix/universal-character-detection') { throw 'Publishing is restricted to the requested repository and branch.' }
$head = (& git -C $root rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $head -ne $env:GITHUB_SHA) { throw 'Publishing commit does not match the checked-out source.' }
$tag = 'v' + $Version
function Find-Release {
    # GitHub's tag endpoint does not expose an unpublished draft. Read the
    # authenticated collection and use its numeric release ID for verification.
    $listJson = & gh api "repos/$env:GITHUB_REPOSITORY/releases?per_page=100"
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect existing releases.' }
    $releases = @($listJson | ConvertFrom-Json)
    $found = @($releases | Where-Object tag_name -EQ $tag)
    if ($found.Count -eq 0) {
        # An edited unpublished draft can expose GitHub's temporary untagged name.
        $found = @($releases | Where-Object { $_.draft -and $_.name -eq "PetTracker Aion v$Version" })
    }
    if ($found.Count -gt 1) { throw 'Ambiguous release tag.' }
    if ($found.Count -eq 1) { return $found[0] }
}
$existing = Find-Release
if ($null -ne $existing) {
    if (!$existing.draft) { throw 'Refusing to overwrite an existing published release.' }
    if ($existing.target_commitish -ne $head) {
        $tagJson = & gh api "repos/$env:GITHUB_REPOSITORY/git/ref/tags/$tag" 2>$null
        if ($LASTEXITCODE -eq 0) { throw 'Refusing to move an existing Git tag.' }
        $comparisonJson = & gh api "repos/$env:GITHUB_REPOSITORY/compare/$($existing.target_commitish)...$head"
        if ($LASTEXITCODE -ne 0) { throw 'Cannot verify the draft source ancestry.' }
        $comparison = $comparisonJson | ConvertFrom-Json
        if ($comparison.status -notin @('ahead', 'identical')) { throw 'Draft source is not an ancestor of this build.' }
    }
} else {
    & gh release create $tag --repo $env:GITHUB_REPOSITORY --target $head --title "PetTracker Aion v$Version" --notes-file (Join-Path $root "docs/RELEASE-$Version.md") --draft
    if ($LASTEXITCODE -ne 0) { throw 'Draft release creation failed.' }
    $existing = Find-Release
}
if ($null -eq $existing -or !$existing.draft) { throw 'Release draft not found.' }
$releaseId = $existing.id
$metadataFile = Join-Path $root 'build/release-metadata.json'
$metadata = @{
    tag_name = $tag; target_commitish = $head; name = "PetTracker Aion v$Version"
    draft = $true; prerelease = $false
    body = [IO.File]::ReadAllText((Join-Path $root "docs/RELEASE-$Version.md"))
}
[IO.File]::WriteAllText($metadataFile, ($metadata | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
& gh api "repos/$env:GITHUB_REPOSITORY/releases/$releaseId" --method PATCH --input $metadataFile | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Cannot preserve the unpublished draft tag and target.' }
& gh release upload $tag @files --repo $env:GITHUB_REPOSITORY --clobber
if ($LASTEXITCODE -ne 0) { throw 'Release asset upload failed.' }
$json = & gh api "repos/$env:GITHUB_REPOSITORY/releases/$releaseId"
if ($LASTEXITCODE -ne 0) { throw 'Cannot verify the uploaded assets.' }
$remote = $json | ConvertFrom-Json
if (!$remote.draft -or $remote.tag_name -ne $tag -or $remote.target_commitish -ne $head -or $remote.assets.Count -ne $files.Count) { throw 'Unexpected draft release contents.' }
foreach ($asset in $remote.assets) {
    if (!$hashes.ContainsKey($asset.name) -or $asset.state -ne 'uploaded' -or $asset.digest -ne ('sha256:' + $hashes[$asset.name])) { throw 'Uploaded release asset digest does not match the verified build.' }
}
$metadata.draft = $false
$metadata.make_latest = 'true'
[IO.File]::WriteAllText($metadataFile, ($metadata | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
& gh api "repos/$env:GITHUB_REPOSITORY/releases/$releaseId" --method PATCH --input $metadataFile | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Release publication failed.' }
Write-Output "Published $tag from $head."
