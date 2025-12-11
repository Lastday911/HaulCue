#Requires -Version 7.0

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('1.1')]
    [string] $ProtocolVersionDecision
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not [BitConverter]::IsLittleEndian) {
    throw 'Fixture generation requires a little-endian host.'
}

$expectedProtocolVersion = '1.1'
# Minor 1 added the world block and validity bits 31 and 32 in formerly
# reserved space. Fixtures of the direct predecessor may be migrated.
$migratesFromProtocolVersion = '1.0'
if ($ProtocolVersionDecision -ne $expectedProtocolVersion) {
    throw "Protocol decision '$ProtocolVersionDecision' does not match '$expectedProtocolVersion'."
}

$existingManifestPath = Join-Path $PSScriptRoot 'manifest.txt'
if (Test-Path -LiteralPath $existingManifestPath) {
    $existingMajor = Get-Content -LiteralPath $existingManifestPath | Where-Object { $_ -like 'protocol_major=*' }
    $existingMinor = Get-Content -LiteralPath $existingManifestPath | Where-Object { $_ -like 'protocol_minor=*' }
    $existingVersion = "$($existingMajor.Split('=')[1]).$($existingMinor.Split('=')[1])"
    if ($existingVersion -notin @($ProtocolVersionDecision, $migratesFromProtocolVersion)) {
        throw "Existing fixtures are protocol $existingVersion; choose and implement a version migration explicitly."
    }
}

$frameSize = 24832
$headerSize = 256
$snapshotOffset = 256
$snapshotSize = 8192
$eventRingOffset = 8448
$eventRecordSize = 256
$eventCapacity = 64

function Set-Bytes([byte[]] $Buffer, [int] $Offset, [byte[]] $Value) {
    [Array]::Copy($Value, 0, $Buffer, $Offset, $Value.Length)
}

function Set-U16([byte[]] $Buffer, [int] $Offset, [uint16] $Value) {
    Set-Bytes $Buffer $Offset ([BitConverter]::GetBytes($Value))
}

function Set-U32([byte[]] $Buffer, [int] $Offset, [uint32] $Value) {
    Set-Bytes $Buffer $Offset ([BitConverter]::GetBytes($Value))
}

function Set-I32([byte[]] $Buffer, [int] $Offset, [int32] $Value) {
    Set-Bytes $Buffer $Offset ([BitConverter]::GetBytes($Value))
}

function Set-U64([byte[]] $Buffer, [int] $Offset, [uint64] $Value) {
    Set-Bytes $Buffer $Offset ([BitConverter]::GetBytes($Value))
}

function Set-I64([byte[]] $Buffer, [int] $Offset, [int64] $Value) {
    Set-Bytes $Buffer $Offset ([BitConverter]::GetBytes($Value))
}

function Set-F64([byte[]] $Buffer, [int] $Offset, [double] $Value) {
    Set-Bytes $Buffer $Offset ([BitConverter]::GetBytes($Value))
}

function Set-F32([byte[]] $Buffer, [int] $Offset, [single] $Value) {
    Set-Bytes $Buffer $Offset ([BitConverter]::GetBytes($Value))
}

function Set-Utf8([byte[]] $Buffer, [int] $Offset, [int] $Capacity, [string] $Text, [bool] $Truncated = $false) {
    $bytes = [Text.UTF8Encoding]::new($false, $true).GetBytes($Text)
    if ($bytes.Length -gt $Capacity) {
        $prefixLength = $Capacity
        while ($prefixLength -gt 0) {
            try {
                [void] [Text.UTF8Encoding]::new($false, $true).GetString($bytes, 0, $prefixLength)
                break
            }
            catch [Text.DecoderFallbackException] {
                $prefixLength--
            }
        }
        $bytes = $bytes[0..($prefixLength - 1)]
        $Truncated = $true
    }
    Set-U16 $Buffer $Offset ([uint16] $bytes.Length)
    Set-U16 $Buffer ($Offset + 2) ([uint16] (1 + $(if ($Truncated) { 2 } else { 0 })))
    Set-Bytes $Buffer ($Offset + 4) $bytes
}

function New-HappyPath {
    $frame = [byte[]]::new($frameSize)
    Set-Bytes $frame 0 ([Text.Encoding]::ASCII.GetBytes("HAULCUE`0"))
    Set-U16 $frame 8 1
    Set-U16 $frame 10 1
    Set-U32 $frame 12 $headerSize
    Set-U32 $frame 16 $frameSize
    Set-U32 $frame 20 $snapshotOffset
    Set-U32 $frame 24 $snapshotSize
    Set-U32 $frame 28 $eventRingOffset
    Set-U32 $frame 32 $eventRecordSize
    Set-U32 $frame 36 $eventCapacity
    Set-U64 $frame 40 42
    Set-U64 $frame 48 ([Convert]::ToUInt64('1122334455667788', 16))
    Set-U64 $frame 56 5000000000
    Set-U64 $frame 64 66
    Set-U64 $frame 72 3
    Set-U64 $frame 80 66
    Set-U64 $frame 88 2
    Set-U64 $frame 128 3
    Set-U64 $frame 136 ((1L -shl 0) -bor (1L -shl 2) -bor (1L -shl 16) -bor (1L -shl 19) -bor (1L -shl 30) -bor (1L -shl 31) -bor (1L -shl 32))

    Set-U32 $frame ($snapshotOffset + 0) $snapshotSize
    Set-U16 $frame ($snapshotOffset + 4) 1
    Set-U16 $frame ($snapshotOffset + 6) 1
    Set-U16 $frame ($snapshotOffset + 8) 0
    Set-U32 $frame ($snapshotOffset + 12) 1
    Set-U64 $frame ($snapshotOffset + 16) 12345
    Set-U64 $frame ($snapshotOffset + 48) ((1L -shl 1) -bor (1L -shl 20))
    Set-U64 $frame ($snapshotOffset + 64) ([Convert]::ToUInt64('8877665544332211', 16))
    Set-F64 $frame ($snapshotOffset + 128) 22.5
    Set-Utf8 $frame ($snapshotOffset + 1296) 128 'München → Köln'
    Set-Utf8 $frame ($snapshotOffset + 1692) 128 (('Z' * 127) + 'ä')

    $world = $snapshotOffset + 7168
    Set-F64 $frame ($world + 0) -12345.5
    Set-F64 $frame ($world + 8) 87.25
    Set-F64 $frame ($world + 16) 6789.125
    Set-F32 $frame ($world + 24) 0.25
    Set-F32 $frame ($world + 28) -0.03125
    Set-F32 $frame ($world + 32) 0.015625
    Set-I32 $frame ($world + 36) 437

    $trailer = $snapshotOffset + 2048
    Set-U32 $frame ($trailer + 0) 512
    Set-U32 $frame ($trailer + 4) 0
    Set-U64 $frame ($trailer + 8) 67
    Set-U64 $frame ($trailer + 16) 1
    Set-Utf8 $frame ($trailer + 96) 64 'trailer-ä'

    foreach ($eventId in 3..66) {
        $slot = ($eventId - 1) % $eventCapacity
        $event = $eventRingOffset + ($slot * $eventRecordSize)
        Set-U32 $frame ($event + 0) $eventRecordSize
        Set-U16 $frame ($event + 4) $(if ($eventId -eq 65) { 2 } elseif ($eventId -eq 66) { 5 } else { 1 })
        Set-U64 $frame ($event + 8) $eventId
        Set-U64 $frame ($event + 16) ([uint64] $eventId * 1000000)
        Set-I64 $frame ($event + 24) (12000 + $eventId)
        Set-I32 $frame ($event + 72) $(if ($eventId -eq 66) { 0 } else { -1 })
        if ($eventId -eq 65) { Set-Utf8 $frame ($event + 80) 128 'München → Köln' }
        if ($eventId -eq 66) { Set-Utf8 $frame ($event + 80) 128 'trailer-ä' }
    }
    return ,$frame
}

function Get-Sha256([byte[]] $Buffer) {
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Buffer)).ToLowerInvariant()
}

$output = $PSScriptRoot
$happy = New-HappyPath
$fixtures = [ordered]@{}
$fixtures['happy-path'] = @{ Bytes = $happy; Expected = 'Ok'; SequenceAfter = 42 }

$odd = $happy.Clone(); Set-U64 $odd 40 43
$fixtures['sequence-odd'] = @{ Bytes = $odd; Expected = 'Updating'; SequenceAfter = 43 }
$fixtures['sequence-changed'] = @{ Bytes = $happy.Clone(); Expected = 'SequenceChanged'; SequenceAfter = 44 }
# An unknown major is announced as 2.0 so the reported version stays independent
# of the current minor.
$unknownMajor = $happy.Clone(); Set-U16 $unknownMajor 8 2; Set-U16 $unknownMajor 10 0
$fixtures['unknown-major'] = @{ Bytes = $unknownMajor; Expected = 'UnsupportedMajor'; SequenceAfter = 42 }
# A writer of protocol 1.0 never sets the bits or bytes that minor 1 added.
$legacyMinor0 = $happy.Clone()
Set-U16 $legacyMinor0 10 0
Set-U64 $legacyMinor0 136 ((1L -shl 0) -bor (1L -shl 2) -bor (1L -shl 16) -bor (1L -shl 19) -bor (1L -shl 30))
[Array]::Clear($legacyMinor0, $snapshotOffset + 7168, 64)
$fixtures['legacy-minor-0'] = @{ Bytes = $legacyMinor0; Expected = 'Ok'; SequenceAfter = 42 }
$safeMinor = [byte[]]::new($frameSize + 256)
[Array]::Copy($happy, 0, $safeMinor, 0, $eventRingOffset)
[Array]::Copy($happy, $eventRingOffset, $safeMinor, $eventRingOffset + 256, $eventRecordSize * $eventCapacity)
Set-U16 $safeMinor 10 2
Set-U32 $safeMinor 16 ($frameSize + 256)
Set-U32 $safeMinor 24 ($snapshotSize + 256)
Set-U32 $safeMinor 28 ($eventRingOffset + 256)
$fixtures['safe-minor'] = @{ Bytes = $safeMinor; Expected = 'Ok'; SequenceAfter = 42 }
$unsafeMinor = $safeMinor.Clone(); Set-U32 $unsafeMinor 24 8191
$fixtures['unsafe-minor-size'] = @{ Bytes = $unsafeMinor; Expected = 'UnsafeLayout'; SequenceAfter = 42 }
$zeroCapacity = $safeMinor.Clone(); Set-U32 $zeroCapacity 36 0
$fixtures['unsafe-minor-zero-capacity'] = @{ Bytes = $zeroCapacity; Expected = 'UnsafeLayout'; SequenceAfter = 42 }
$badMagic = $happy.Clone(); $badMagic[0] = 0
$fixtures['corrupt-magic'] = @{ Bytes = $badMagic; Expected = 'InvalidMagic'; SequenceAfter = 42 }
$fixtures['truncated-frame'] = @{ Bytes = $happy[0..38]; Expected = 'FrameTooShort'; SequenceAfter = 42 }
$fixtures['truncated-sequence'] = @{ Bytes = $happy[0..46]; Expected = 'FrameTooShort'; SequenceAfter = 42 }
$fixtures['truncated-snapshot'] = @{ Bytes = $happy[0..999]; Expected = 'UnsafeLayout'; SequenceAfter = 42 }
$fixtures['truncated-event-ring'] = @{ Bytes = $happy[0..($eventRingOffset + 99)]; Expected = 'UnsafeLayout'; SequenceAfter = 42 }
$badOffset = $happy.Clone(); Set-U32 $badOffset 28 300
$fixtures['corrupt-offset'] = @{ Bytes = $badOffset; Expected = 'UnsafeLayout'; SequenceAfter = 42 }
$badEvent = $happy.Clone(); Set-U64 $badEvent ($eventRingOffset + 256 + 8) 999
$fixtures['event-slot-mismatch'] = @{ Bytes = $badEvent; Expected = 'EventGap'; SequenceAfter = 42 }
$badUtf8 = $happy.Clone(); $badUtf8[$snapshotOffset + 1296 + 4] = 0xC0
$fixtures['invalid-utf8'] = @{ Bytes = $badUtf8; Expected = 'Ok'; SequenceAfter = 42 }
$badUtf8Length = $happy.Clone(); Set-U16 $badUtf8Length ($snapshotOffset + 1296) 129
$fixtures['invalid-utf8-length'] = @{ Bytes = $badUtf8Length; Expected = 'Ok'; SequenceAfter = 42 }
$badUtf8Flags = $happy.Clone(); Set-U16 $badUtf8Flags ($snapshotOffset + 1296 + 2) 5
$fixtures['invalid-utf8-flags'] = @{ Bytes = $badUtf8Flags; Expected = 'Ok'; SequenceAfter = 42 }
$badUtf8Truncation = $happy.Clone(); Set-U16 $badUtf8Truncation ($snapshotOffset + 1296 + 2) 2
$fixtures['invalid-utf8-truncated-without-valid'] = @{ Bytes = $badUtf8Truncation; Expected = 'Ok'; SequenceAfter = 42 }
$badShortUtf8 = $happy.Clone(); $badShortUtf8[$snapshotOffset + 2048 + 96 + 4] = 0xC0
$fixtures['invalid-short-utf8'] = @{ Bytes = $badShortUtf8; Expected = 'Ok'; SequenceAfter = 42 }
$missingValidity = $happy.Clone(); Set-U64 $missingValidity 136 ((1L -shl 0) -bor (1L -shl 19) -bor (1L -shl 30))
$fixtures['missing-value-validity'] = @{ Bytes = $missingValidity; Expected = 'Ok'; SequenceAfter = 42 }
$badSnapshotStructure = $happy.Clone(); Set-U32 $badSnapshotStructure $snapshotOffset 8191
$fixtures['corrupt-snapshot-structure'] = @{ Bytes = $badSnapshotStructure; Expected = 'UnsafeLayout'; SequenceAfter = 42 }
$badEventStructure = $happy.Clone(); Set-U32 $badEventStructure ($eventRingOffset + (2 * $eventRecordSize)) 255
$fixtures['corrupt-event-structure'] = @{ Bytes = $badEventStructure; Expected = 'UnsafeLayout'; SequenceAfter = 42 }
$badTrailerCount = $happy.Clone(); Set-U32 $badTrailerCount ($snapshotOffset + 12) 11
$fixtures['corrupt-trailer-count'] = @{ Bytes = $badTrailerCount; Expected = 'UnsafeLayout'; SequenceAfter = 42 }
$badTrailerStructure = $happy.Clone(); Set-U32 $badTrailerStructure ($snapshotOffset + 2048) 511
$fixtures['corrupt-trailer-structure'] = @{ Bytes = $badTrailerStructure; Expected = 'UnsafeLayout'; SequenceAfter = 42 }
$missingTrailerPresence = $happy.Clone(); Set-U64 $missingTrailerPresence ($snapshotOffset + 2048 + 8) (1L -shl 6)
$fixtures['missing-trailer-presence'] = @{ Bytes = $missingTrailerPresence; Expected = 'Ok'; SequenceAfter = 42 }
$maxEvent = $happy.Clone()
Set-U64 $maxEvent 64 ([uint64]::MaxValue)
Set-U64 $maxEvent 72 ([uint64]::MaxValue)
Set-U64 $maxEvent ($eventRingOffset + (62 * $eventRecordSize) + 8) ([uint64]::MaxValue)
$fixtures['event-id-max'] = @{ Bytes = $maxEvent; Expected = 'Ok'; SequenceAfter = 42 }

$manifest = @(
    '# Changing fixture bytes requires an explicit protocol major/minor decision here.',
    'fixture_schema=1',
    'protocol_major=1',
    'protocol_minor=1',
    'digest=sha256',
    'name|file|expected|sequence_after_copy|digest'
)
foreach ($entry in $fixtures.GetEnumerator()) {
    $fileName = "$($entry.Key).bin"
    [IO.File]::WriteAllBytes((Join-Path $output $fileName), $entry.Value.Bytes)
    $manifest += "$($entry.Key)|$fileName|$($entry.Value.Expected)|$($entry.Value.SequenceAfter)|$(Get-Sha256 $entry.Value.Bytes)"
}
[IO.File]::WriteAllText(
    (Join-Path $output 'manifest.txt'),
    ($manifest -join "`n") + "`n",
    [Text.UTF8Encoding]::new($false))
