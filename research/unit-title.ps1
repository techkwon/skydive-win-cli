# 제목 답 파싱·꼴 맞추기를 Skydive 없이 확인한다(Windows PowerShell 5.1로 실행: powershell -File unit-title.ps1)
$asm = [Reflection.Assembly]::LoadFile((Resolve-Path (Join-Path $PSScriptRoot '..\src\bin\Release\skydive-win-cli.exe')))
$flags = [Reflection.BindingFlags]'Public,NonPublic,Static,Instance'
$fmt = $asm.GetType('SkydiveWinCli.AnswerFormatter'); $resT = $asm.GetType('SkydiveWinCli.Result'); $reqT = $asm.GetType('SkydiveWinCli.TitleRequest')
$fail = 0
function Apply($text, $linesFlag, $format) {
    $r = [Activator]::CreateInstance($resT, $true)
    $ok = $fmt.GetMethod('Apply', $flags).Invoke($null, @($r, $text, $linesFlag, $format))
    [pscustomobject]@{ ok = $ok; json = $resT.GetMethod('ToJson').Invoke($r, @()); answer = $resT.GetField('Answer', $flags).GetValue($r) }
}
function Check($name, $cond) { if ($cond) { "PASS $name" } else { "FAIL $name"; $script:fail++ } }
Add-Type -AssemblyName System.Web.Extensions
$js = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$a = Apply '{"d":"\/Date(0)\/","n":12345678901234567890,"f":1.5,"t":true,"z":null,"s":"a<b"}' $false 'json'
Check 'json 날짜 꼴 문자열도 유효한 봉투' ($a.ok -and ($js.DeserializeObject($a.json) -ne $null))
"  $($a.answer)"
$a = Apply ('["a' + [char]27 + '[2Jb"]') $false 'lines'; Check 'lines: ESC 든 줄 거부(날것)' (-not $a.ok)
$a = Apply '["a\u001b[2Jb"]' $false 'lines'; Check 'lines: ESC 든 줄 거부(이스케이프)' (-not $a.ok)
$a = Apply '["x\u001by"]' $false 'json'; Check 'json: 제어 문자는 이스케이프돼 나감' ($a.ok -and $a.answer -notmatch [char]27 -and $a.answer -match 'u001b')
$a = Apply '[]' $false 'lines'; Check 'lines: 빈 배열 허용' ($a.ok -and $a.answer -eq '')
$a = Apply '["red","green"]' $false 'lines'; Check 'lines: 줄 바꿈으로 이음' ($a.answer -eq "red`ngreen")
$a = Apply 'not json' $false 'json'; Check 'json: 꼴이 아니면 거부' (-not $a.ok)
$a = Apply '"just a string"' $false 'json'; Check 'json: 객체·배열만' (-not $a.ok)
$req = [Activator]::CreateInstance($reqT, $flags, $null, @('text'), $null)
$m = $reqT.GetField('Marker', $flags).GetValue($req)
function Parse($title) { $p = @($title, $null, $false, $false); $ok = $reqT.GetMethod('TryParse', $flags).Invoke($req, $p); [pscustomobject]@{ ok = $ok; text = $p[1]; blocked = $p[2]; lines = $p[3] } }
$p = Parse "OK 42 $m"; Check '제목: OK' ($p.ok -and $p.text -eq '42' -and -not $p.blocked)
$p = Parse "NO cannot see it $m"; Check '제목: NO는 blocked' ($p.ok -and $p.blocked -and $p.text -eq 'cannot see it')
$p = Parse "OK 42 DEADBEEF"; Check '제목: 다른 표식 거부' (-not $p.ok)
$p = Parse "OK 42"; Check '제목: 표식 없음 거부' (-not $p.ok)
$p = Parse "OK LINES [`"a`",`"b`"] $m"; Check '제목: LINES' ($p.ok -and $p.lines -and $p.text -eq '["a","b"]')
$p = Parse "OK <answer> $m"; Check '제목: 자리 표시 그대로면 거부' (-not $p.ok)
$i = $reqT.GetMethod('Instructions', $flags).Invoke($req, @("a`tb`r`nc"))
Check '지시문: 탭·줄 바꿈은 빈칸' ($i.StartsWith('a b  c Finish silently') -and $i.Contains($m))
"실패 $fail 건"; exit $fail
