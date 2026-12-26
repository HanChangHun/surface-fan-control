using System;

// Standalone console tests. Only the status text is constructed, never a control.
// From the repository root in PowerShell:
// $exe = Join-Path $env:TEMP ("CompactStatus-" + [Guid]::NewGuid() + ".exe")
// $sources = 'src\ShellStyle.cs','src\VisualControls.cs','src\FanCeiling.cs','src\SurfaceFanProtocolV2.cs','tests\CompactStatusTextTests.cs'
// $refs = '/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Management.dll'
// & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /codepage:65001 "/out:$exe" $refs $sources
// if ($LASTEXITCODE -eq 0) { & $exe }
internal static class CompactStatusTextTests {
    static int checks;

    static void Check(string input, string brief, bool hasDetails) {
        var status = new CompactStatusText(input);
        if (status.Message != (input ?? "") || status.Brief != brief || status.HasDetails != hasDetails)
            throw new Exception(String.Format("Input [{0}]: expected [{1}], details={2}; got [{3}], brief=[{4}], details={5}.",
                input, brief, hasDetails, status.Message, status.Brief, status.HasDetails));
        checks++;
    }

    static void CheckFallback() {
        Check(null, "", false);
        Check("", "", false);
        Check("  연결 중…  ", "  연결 중…  ", false);
        Check("최신 버전입니다.", "최신 버전입니다.", false);
        string prefix = new string('가', 24);
        Check(prefix, prefix, false);
        Check(prefix + "나", prefix + "나", true);
        Check(prefix + "나다", prefix + "…", true);
    }

    static void CheckPhrases() {
        Check("장치에 연결됨.", "연결됨", false);
        Check("요청 전송됨.", "요청 전송됨", false);
        Check("요청 적용 중…", "요청 중", false);
        Check("정상 팬 상태로 복귀 중…", "종료 중", false);
        Check("트레이 숨김 확인 완료", "연결됨", false);
        Check("로그인 시 트레이에서 실행합니다.", "자동 시작 켜짐", false);
        Check("자동 시작을 해제했습니다.", "자동 시작 꺼짐", false);
        Check("진단 정보를 저장했습니다.", "진단 저장됨", false);
        Check("이미 최신입니다.", "최신 버전", false);
        Check("릴리스 확인 중…", "업데이트 확인 중", false);
        Check("작업 실패", "확인 필요", false);
        Check("입력 오류", "확인 필요", false);
        Check("지원하지 않는 형식", "확인 필요", false);
    }

    static void CheckPrecedence() {
        Check("요청 적용 후 요청 전송됨", "요청 전송됨", false);
        Check("오류: 릴리스 확인 실패", "업데이트 확인 중", false);
        Check(new string('x', 40) + "오류", "확인 필요", true);
        Check(new string('x', 40) + "요청 전송됨, 연결됨", "연결됨", true);
    }

    static int Main() {
        try {
            CheckFallback();
            CheckPhrases();
            CheckPrecedence();
            Console.WriteLine("PASS: {0} compact status text cases.", checks);
            return 0;
        } catch (Exception error) {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }
}
