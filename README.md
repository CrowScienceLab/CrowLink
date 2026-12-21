# CrowLink 2.5

Windows PC 여러 대를 마우스와 키보드 한 세트로 제어하고, 휴대폰을 무선 터치패드로 쓰거나 PC와 파일을 주고받는 무료 앱입니다.

[Windows x64 설치 EXE](https://github.com/CrowScienceLab/CrowLink/releases/download/v2.5.0/CrowLink-2.5.0-Setup-win-x64.exe) · [Microsoft Store](https://apps.microsoft.com/detail/9P403J44VCFX) · [한국어 사용 설명서](https://github.com/CrowScienceLab/CrowLink/releases/download/v2.5.0/CrowLink-2.5.0-Manual-KO.html) · [릴리스 노트](https://github.com/CrowScienceLab/CrowLink/releases/download/v2.5.0/RELEASE-v2.5.0.md) · [SHA-256](https://github.com/CrowScienceLab/CrowLink/releases/download/v2.5.0/SHA256-v2.5.0.txt)

## 2.5의 새 기능

**공용 Wi-Fi에서 기기끼리 연결할 수 없을 때, 휴대폰의 블루투스 테더링으로 PC와 휴대폰을 연결할 수 있습니다.** 휴대폰에 별도 앱을 설치할 필요가 없습니다.

1. Windows에서 PC와 휴대폰을 페어링하고 휴대폰의 블루투스 테더링을 켭니다.
2. CrowLink의 **휴대폰** 메뉴에서 **블루투스 테더링**을 선택합니다. 페어링한 휴대폰이 한 대면 Windows가 개인 영역 네트워크(PAN)에 자동으로 연결하도록 CrowLink가 요청합니다.
3. 연결이 되면 휴대폰으로 QR 코드를 스캔합니다. 브라우저에 6자리 코드를 입력하고 PC에서 승인하세요.

처음 실행할 때 기기 등록부터 QR 인증까지 네 단계로 안내합니다. **PC 연결** 화면에서 안내를 다시 열 수 있습니다. 휴대폰 화면에서는 네트워크 연결과 사용자 인증 상태를 따로 확인하고, 인증 전에도 **블루투스 끊기**를 누를 수 있습니다.

정상 종료 시 CrowLink는 연결하거나 인증에 사용한 PAN의 해제를 시도합니다. 페어링은 유지됩니다. PC가 휴대폰 데이터를 사용할 수 있으며, 해제하면 해당 연결을 쓰던 PC 인터넷도 끊길 수 있습니다. 갤럭시에서 실기 확인했으며 다른 Android 기기와 iPhone은 미검증입니다. Windows와 기기에 따라 수동 연결·해제가 필요합니다.

작은 화면에 맞춰 연결 화면과 메뉴 아이콘을 개선했습니다. 앱을 다시 실행하면 기존 창으로 돌아갑니다.

## CrowLink로 할 수 있는 일

| 기능 | 사용 방법 |
| --- | --- |
| PC 연결 | 같은 로컬 네트워크에서 다른 PC를 검색하거나 주소를 입력합니다. 상대방이 승인하면 연결됩니다. |
| 마우스·키보드 공유 | PC 간 화면 배치를 맞춘 뒤 포인터를 모니터 경계 너머로 옮겨 다른 PC를 조작합니다. **Ctrl+Alt+Esc**로 제어를 중지합니다. |
| 파일·클립보드 공유 | 파일과 폴더, 복사한 텍스트와 이미지를 전송합니다. 진행 상황을 확인하고 전송을 취소할 수 있습니다. |
| 신속 전송 | 두 PC에서 허용하면 지원하는 문서, 미디어 또는 ZIP 파일 하나를 빠르게 복사합니다. |
| 휴대폰 터치패드 | 같은 Wi-Fi·유선 LAN 또는 블루투스 테더링으로 연결해 휴대폰 브라우저에서 포인터, 스크롤, 키보드, 펜, 레이저 포인터와 화이트보드를 사용합니다. |
| 휴대폰과 PC 간 채팅 | 글을 복사하고 사진, PDF, HWP 등을 주고받습니다. 첨부 파일은 상대가 수락하면 전송합니다. |

채팅 글은 자동 저장하지 않습니다. PC에서는 수신이 끝난 첨부를 설정한 수신 폴더의 **MobileChat**에 저장합니다. 휴대폰에서는 브라우저 다운로드 목록을 확인하세요. 앱 설정에서 수신 폴더, 입력 감도와 테마를 바꿀 수 있습니다.

## CrowLink 2.01 업데이트 버튼 오류 안내

기존 2.01에서 업데이트 버튼을 눌러도 다운로드 페이지로 이동하지 않으면 설치 경로에 따라 아래 방법을 사용하세요.

- **일반판(GitHub·까마구 과학교실 자료실)** — 기존 설치를 삭제하지 마세요. CrowLink를 완전히 종료한 뒤 [최신 설치 EXE](https://github.com/CrowScienceLab/CrowLink/releases/download/v2.5.0/CrowLink-2.5.0-Setup-win-x64.exe)를 실행해 기존 설치 위치에 덮어 설치하세요.
- **Microsoft Store판** — Microsoft Store의 **라이브러리**에서 업데이트를 확인하세요. 2.5가 표시되지 않으면 Store 배포 후 다시 확인하세요. 일반판 EXE를 설치할 필요가 없습니다.

2.5부터 일반판은 GitHub 설치 파일을 받아 SHA-256을 검증한 뒤 실행 여부를 묻습니다. Store판은 사용자 승인 후 Microsoft Store에 업데이트 설치를 요청합니다.

## 사용 환경

Windows 10 버전 2004 이상 x64용입니다. 일반 설치판에는 .NET 런타임이 포함됩니다. Windows 패키지 버전은 2.5.0.0이며 GitHub 태그는 v2.5.0입니다.

모바일 HTTP/WebSocket 통신은 암호화되지 않습니다. 신뢰하는 기기와 네트워크에서만 사용하고 인터넷에 포트를 공개하지 마세요. PC 연결은 TCP 45100, 검색은 UDP 45101, 모바일 연결은 TCP 45102를 사용합니다. 앱이 방화벽 정책을 바꾸지는 않습니다. 관리자 창과 Ctrl+Alt+Delete 제어는 지원하지 않습니다.

## 개발 및 테스트

.NET 10 SDK와 Node.js가 필요합니다. 저장소 루트에서 실행하세요.

~~~powershell
dotnet run --project tests/CrowLink.Tests/CrowLink.Tests.csproj -c Release
node tests/mobile-gestures.cjs
~~~

© 2026 CrowScienceLab · [MIT License](LICENSE)
