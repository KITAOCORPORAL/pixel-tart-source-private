param([Parameter(Mandatory)][string]$FileName)

# Accept one Windows shell-link filename. Paths, alternate streams, ambiguous
# trailing characters and Win32 device names cannot name a desktop shortcut.
if ($FileName.Length -gt 255 -or $FileName -cne $FileName.Trim() -or
    $FileName.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0 -or
    [IO.Path]::GetExtension($FileName) -ine '.lnk') {
    throw 'ShortcutFileName must be a single valid Windows .lnk filename.'
}
$stem = [IO.Path]::GetFileNameWithoutExtension($FileName)
if ([string]::IsNullOrWhiteSpace($stem) -or $stem.TrimEnd(' ','.') -cne $stem -or
    $stem -match '^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[1-9¹²³])(?:\.|$)') {
    throw 'ShortcutFileName must include a usable Windows filename before .lnk.'
}
Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) $FileName
