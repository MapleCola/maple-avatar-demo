# 메이플 펫

메이플스토리 캐릭터를 최대 두 명까지 바탕화면에 띄울 수 있습니다. 캐릭터들은 각자 창틀을 오르내리고, 피곤하면 앉아 쉬고, 우연히 마주치면 가끔 인사합니다.

## 다운로드 · 1.22.0

| 다운로드 | 실행 조건 | 압축을 풀고 열 파일 |
| --- | --- | --- |
| [Windows x64](https://github.com/MapleCola/maple-avatar-demo/releases/download/v1.22.0/Maple-Pet-1.22.0-win-x64.zip) | [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/ko-kr/download/dotnet/8.0) | `메이플 펫.exe` |
| [Mac · Apple Silicon](https://github.com/MapleCola/maple-avatar-demo/releases/download/v1.22.0/Maple-Pet-1.22.0-mac-arm64.zip) | macOS 14.4 이상 | `메이플 펫.app` |

Windows 실행 파일은 서명이 없고 Mac 앱은 Apple 공증을 받지 않아 실행 경고가 나타날 수 있습니다. Windows판은 Mac에서 빌드했으며 실제 Windows 환경에서의 실행은 확인하지 않았습니다.

[릴리스 안내](https://github.com/MapleCola/maple-avatar-demo/releases/tag/v1.22.0) · [SHA-256 체크섬](https://github.com/MapleCola/maple-avatar-demo/releases/download/v1.22.0/Maple-Pet-1.22.0-SHA256SUMS.txt)

## 산책 시작하기

**샘플로 체험하기** · Windows에서는 **캐릭터 연결 → 샘플 2명**을 선택하세요. Mac에서는 처음 실행하면 로봇 두 명이 바로 산책합니다. API 키는 필요 없습니다.

**내 캐릭터 연결하기** · **캐릭터 연결**에서 본인의 [NEXON Open API](https://openapi.nexon.com/) 키를 입력하세요. 공용 기기에서는 키 저장을 해제하세요. **목록 조회**를 누르고 한 명이나 두 명을 고른 뒤 **선택한 캐릭터로 산책**을 누르세요.

캐릭터를 짧게 클릭하면 무작위로 표정을 짓습니다. 반응이 끝난 뒤 다시 클릭할 수 있습니다. 드래그해 창 윗부분에 놓아 보세요. 발 디딜 자리가 있으면 그 위를 걷습니다.

- **설정**에서 캐릭터별로 걷기, 점프, 밧줄·사다리, 생활 행동의 빈도를 각각 0(끔)∼5(활발)로 조절합니다.
- **동작 보기**에서 캐릭터의 동작과 표정 42종을 미리 봅니다.
- 캐릭터를 **우클릭**하면 주간 보스, 일일 퀘스트, 몬스터파크, 수로, 에픽던전을 확인할 수 있습니다. **자세히 보기**로 그 캐릭터의 **내 캐릭터** 화면을 엽니다.
- **내 캐릭터**에서 항목을 펼치면 보스별 난이도, 퀘스트별 지역, 이용 횟수와 점수를 볼 수 있습니다. 기록이 없는 항목에는 **미확인**이 표시됩니다. 로봇은 예시 기록을 사용합니다.
- 실제 캐릭터의 일일 퀘스트를 펼치면 넥슨에서 제공하는 지역 심볼을 불러옵니다. 심볼이 없거나 연결할 수 없는 항목도 이름과 진행 상태로 확인할 수 있습니다.

## 업데이트와 종료

왼쪽 아래 **업데이트** 옆에 빨간 점이 뜨면 새 버전이 있습니다. 버튼을 누르면 설치 후 앱이 다시 시작됩니다.

창을 닫아도 산책은 계속됩니다. 완전히 종료하려면 Windows에서는 알림 영역의 아이콘을 우클릭해 **앱 종료**를, Mac에서는 메뉴 막대의 잎사귀를 눌러 **메이플 펫 종료**를 선택하세요.

[Windows 사용법과 빌드](Windows/README.md) · [Mac 사용법](Mac/README.md) · [Mac 빌드](Mac/BUILD.md) · [업데이트와 복구](UPDATES.md)

메이플스토리 게임 데이터 제공 · 넥슨코리아

Data based on NEXON Open API
