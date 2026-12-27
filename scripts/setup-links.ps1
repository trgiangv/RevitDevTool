# Creates the local folder links of a checkout. Run once per checkout or worktree.
# Add a line for a new link, and add its path to .gitignore.
$links = [ordered]@{
    '.claude/skills' = '.agents/skills'
}

. (Join-Path $PSScriptRoot '_lib.ps1')
Assert-RepoRoot

foreach ($entry in $links.GetEnumerator()) {
    $link = Join-RepoPath $entry.Key
    $target = (Resolve-Path -LiteralPath (Join-RepoPath $entry.Value)).Path
    $existing = Get-Item -LiteralPath $link -Force -ErrorAction Ignore

    if (-not $existing) {
        New-Item -ItemType Directory -Force (Split-Path $link) | Out-Null
        New-Item -ItemType Junction -Path $link -Target $target | Out-Null
        "Linked $($entry.Key) -> $($entry.Value)"
    }
    elseif ($existing.LinkType -and $existing.Target -eq $target) {
        "Already linked: $($entry.Key)"
    }
    else {
        throw "$link exists and does not link to $target. Move it away first."
    }
}
