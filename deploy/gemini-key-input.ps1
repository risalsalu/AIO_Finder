function ConvertTo-GeminiKeyInput {
    param([string]$Value)
    # Some terminal/Read-Host combinations retain bracketed-paste control markers.
    $candidate = ($Value -replace '\x1B\[(?:200|201)~', '' -replace '[\u200B-\u200D\uFEFF]', '').Trim()
    if ($candidate -match '^(?:export\s+)?(?:GEMINI_API_KEY|GOOGLE_API_KEY)\s*=\s*(.+)$') {
        $candidate = $Matches[1].Trim()
    }
    if ($candidate.Length -ge 2) {
        $first = $candidate[0]; $last = $candidate[$candidate.Length - 1]
        if (($first -eq [char]34 -and $last -eq [char]34) -or ($first -eq [char]39 -and $last -eq [char]39)) {
            $candidate = $candidate.Substring(1, $candidate.Length - 2).Trim()
        }
    }
    if ($candidate -notmatch '^[A-Za-z0-9_.-]{20,200}$') {
        return $null
    }
    return $candidate
}

function Get-GeminiKeyInputDiagnostic {
    param([string]$Value)
    $characters = $Value.ToCharArray()
    $controls = @($characters | Where-Object { [char]::IsControl($_) }).Count
    $whitespace = @($characters | Where-Object { [char]::IsWhiteSpace($_) }).Count
    $nonAscii = @($characters | Where-Object { [int]$_ -gt 127 }).Count
    $punctuation = @($characters | Where-Object { [int]$_ -le 127 -and -not [char]::IsLetterOrDigit($_) -and $_ -ne '_' -and $_ -ne '-' -and -not [char]::IsWhiteSpace($_) -and -not [char]::IsControl($_) }).Count
    $maskedOnly = $Value.Trim() -match '^\*+$'
    return "Safe diagnostic: length=$($Value.Length); control characters=$controls; whitespace=$whitespace; non-ASCII=$nonAscii; other punctuation=$punctuation; only asterisks=$maskedOnly. No key characters displayed."
}
