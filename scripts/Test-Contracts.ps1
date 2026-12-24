param(
    [Parameter(Mandatory=$true)][string]$BaseUrl,
    [switch]$IncludeAI
)
$ErrorActionPreference = 'Stop'
$BaseUrl = $BaseUrl.TrimEnd('/')
if ($BaseUrl -notmatch '^https?://') { throw 'Provide a valid HTTP(S) test API URL.' }
$script:pass = 0; $script:fail = 0
function Request($method, $path, $body = $null, $token = '') {
    $requestArgs = @{Uri="$BaseUrl$path"; Method=$method; UseBasicParsing=$true; TimeoutSec=45; ErrorAction='Stop'}
    if ($token) { $requestArgs.Headers = @{Authorization="Bearer $token"} }
    if ($null -ne $body) { $requestArgs.ContentType='application/json'; $requestArgs.Body=($body | ConvertTo-Json -Compress) }
    try {
        $r = Invoke-WebRequest @requestArgs
        $j = $null
        if ($r.Content) { $j = ConvertFrom-Json -InputObject $r.Content }
        return @{ Status=[int]$r.StatusCode; Json=$j }
    } catch {
        if ($_.Exception.Response) { return @{ Status=[int]$_.Exception.Response.StatusCode; Json=$null } }
        throw
    }
}
function Check($name,[bool]$ok) {
    if ($ok) { $script:pass++; Write-Output "PASS $name" }
    else { $script:fail++; Write-Output "FAIL $name" }
}
# A disposable account; its random password and token are not printed.
$account = @{
    email=("contract-" + [guid]::NewGuid().ToString('N') + '@example.com')
    password=("T!" + [guid]::NewGuid().ToString('N'))
    name='Contract Test Fan'
}
$r = Request GET '/api/health'
Check 'health HTTP 200 and status ok' ($r.Status -eq 200 -and $r.Json.status -eq 'ok')
$r = Request POST '/api/auth/signup' $account
Check 'signup returns fan and token' ($r.Status -eq 200 -and $r.Json.user.role -eq 'fan' -and [bool]$r.Json.token)
if ($r.Status -ne 200 -or !$r.Json.token) { throw 'Signup failed; dependent checks cannot run.' }
$token = $r.Json.token
$r = Request POST '/api/auth/signup' $account
Check 'duplicate email rejected 409' ($r.Status -eq 409)
$r = Request POST '/api/auth/login' @{email=$account.email;password=$account.password}
Check 'login returns token and fan' ($r.Status -eq 200 -and [bool]$r.Json.token -and $r.Json.user.role -eq 'fan')
$r = Request POST '/api/auth/login' @{email=$account.email;password='deliberately-wrong'}
Check 'wrong password rejected 401' ($r.Status -eq 401)
$r = Request GET '/api/matches'
Check 'matches public list includes demo' ($r.Status -eq 200 -and @($r.Json | Where-Object id -eq 'demo').Count -eq 1)
$r = Request GET '/api/matches/demo'
Check 'demo scorecard' ($r.Status -eq 200 -and $r.Json.id -eq 'demo' -and $null -ne $r.Json.lastSeq)
if ($r.Status -ne 200) { throw 'The demo match is unavailable.' }
$anchor = [Math]::Max(0, ([long]$r.Json.lastSeq - 5))
$r = Request GET "/api/matches/demo/balls?since=$anchor"
$last = $anchor
$ordered = ($r.Status -eq 200 -and $null -ne $r.Json -and $null -ne $r.Json.PSObject.Properties['balls'])
foreach ($ball in @($r.Json.balls)) {
    if ($null -eq $ball) { continue }
    if ($ball.type -ne 'ball' -or [long]$ball.seq -ne ($last+1)) { $ordered=$false }
    $last=[long]$ball.seq
}
Check 'ball history shape and contiguous sequence' $ordered
$r = Request GET '/api/matches/demo/balls?since=-1'
Check 'negative sequence rejected 400' ($r.Status -eq 400)
$r = Request GET '/api/matches/not-a-real-match'
Check 'unknown match rejected 404' ($r.Status -eq 404)
$r = Request GET '/api/matches/demo/leaderboard'
Check 'leaderboard response shape' ($r.Status -eq 200 -and $null -ne $r.Json.PSObject.Properties['leaderboard'])
$r = Request GET '/api/matches/demo/chat'
Check 'chat history response shape' ($r.Status -eq 200 -and $null -ne $r.Json.PSObject.Properties['messages'])
$r = Request POST '/api/matches/demo/simulate'
Check 'anonymous simulate denied 401' ($r.Status -eq 401)
$r = Request POST '/api/matches/demo/simulate' $null $token
Check 'fan simulate denied 403' ($r.Status -eq 403)
$r = Request POST '/api/matches/demo/predictions' @{innings=1;over=0;bucket='0-5'}
Check 'anonymous prediction denied 401' ($r.Status -eq 401)
$r = Request POST '/api/matches/demo/predictions' @{innings=1;over=0;bucket='invalid'} $token
Check 'invalid bucket rejected 400' ($r.Status -eq 400)
$r = Request POST '/api/matches/demo/ask' @{question='What is the score?'}
Check 'anonymous ask denied 401' ($r.Status -eq 401)
$r = Request POST '/api/matches/demo/chat' @{text='Hello'}
Check 'anonymous chat denied 401' ($r.Status -eq 401)
$prediction = $null
for ($i=0; $i -lt 3; $i++) {
    $r = Request GET '/api/matches/demo/predictions/next'
    if ($r.Status -ne 200) { break }
    $body = @{innings=$r.Json.innings;over=$r.Json.over;bucket='0-5'}
    $prediction = Request POST '/api/matches/demo/predictions' $body $token
    if ($prediction.Status -eq 200) { break }
}
Check 'fan can create current prediction' ($null -ne $prediction -and $prediction.Status -eq 200 -and $prediction.Json.bucket -eq '0-5')
if ($null -ne $prediction -and $prediction.Status -eq 200) {
    $r = Request POST '/api/matches/demo/predictions' $body $token
    Check 'same over prediction rejected 409' ($r.Status -eq 409)
}
$r = Request GET '/api/matches/demo/predictions' $null $token
Check 'fan prediction history shape' ($r.Status -eq 200 -and $null -ne $r.Json.PSObject.Properties['predictions'])
# Real WebSocket connection: replay recent deliveries, then continue in sequence.
$r = Request GET '/api/matches/demo'
$since = [Math]::Max(0, ([long]$r.Json.lastSeq - 3))
$wsUrl = $BaseUrl -replace '^http','ws'
$ws = [System.Net.WebSockets.ClientWebSocket]::new()
$cts = [System.Threading.CancellationTokenSource]::new(20000)
$buffer = New-Object byte[] 8192
$seq = $since
$count = 0
$valid = $true
try {
    $ws.ConnectAsync([uri]"$wsUrl/ws?matchId=demo&since=$since", $cts.Token).GetAwaiter().GetResult()
    while ($count -lt 3) {
        $stream = [System.IO.MemoryStream]::new()
        try {
            do {
                $frame = $ws.ReceiveAsync([ArraySegment[byte]]::new($buffer), $cts.Token).GetAwaiter().GetResult()
                if ($frame.MessageType -eq [System.Net.WebSockets.WebSocketMessageType]::Close) { throw 'Socket closed before replay completed.' }
                $stream.Write($buffer,0,$frame.Count)
            } until ($frame.EndOfMessage)
            $event = [Text.Encoding]::UTF8.GetString($stream.ToArray()) | ConvertFrom-Json
            if ($event.type -eq 'ball') {
                if ([long]$event.seq -ne ($seq+1)) { $valid=$false }
                $seq=[long]$event.seq
                $count++
            }
        } finally { $stream.Dispose() }
    }
} catch { $valid=$false }
finally { $ws.Abort(); $ws.Dispose(); $cts.Dispose() }
Check 'WebSocket receives three ordered ball events' ($valid -and $count -eq 3)
if ($IncludeAI) {
    $r = Request POST '/api/matches/demo/chat' @{text='Good cricket match!'} $token
    Check 'normal chat accepted' ($r.Status -eq 200 -and $r.Json.type -eq 'chat')
    $r = Request POST '/api/matches/demo/ask' @{question='What is the current score?'} $token
    Check 'Q&A response contains answer' ($r.Status -eq 200 -and [bool]$r.Json.answer)
} else { Write-Output 'SKIP provider-backed chat and Q&A (enable explicitly with -IncludeAI)' }
Write-Output "SUMMARY Passed=$script:pass Failed=$script:fail"
if ($script:fail -gt 0) { exit 1 }
