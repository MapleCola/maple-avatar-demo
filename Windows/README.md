# 아바타 동작 보기와 산책 · Windows

[Windows x64 실행본 ZIP](https://github.com/MapleCola/maple-avatar-demo/blob/main/MapleAvatar-1.0-win-x64.zip) · [전체 로드맵](https://github.com/MapleCola/maple-avatar-demo#로드맵)

macOS 데모의 동작 목록과 재생 규칙을 C#과 WPF로 구현했습니다. 뷰어와 산책은 **선택한 한 캐릭터**의 프레임을 공유합니다. 여러 캐릭터를 동시에 표시하는 기능은 아직 없습니다.

## 이 PC에서 시작하기

Windows x64와 .NET 8 데스크톱 런타임이 필요합니다. 설치 여부는 PowerShell에서 `dotnet --list-runtimes`를 실행해 `Microsoft.WindowsDesktop.App 8.0.x`가 있는지 확인하세요. [Microsoft .NET 8 다운로드](https://dotnet.microsoft.com/ko-kr/download/dotnet/8.0)에서 데스크톱 런타임을 받을 수 있습니다.

1. 실행본 ZIP의 압축을 풀고 `MapleAvatar.exe`를 엽니다. 처음에는 인터넷 없이 픽셀 로봇 샘플이 바로 나옵니다. 샘플은 42개 동작의 113개 프레임 위치를 시험하는 용도입니다. 게임 이미지는 포함하지 않습니다.
2. 왼쪽 목록에서 동작을 고릅니다. 방향키로 이동하고 스페이스로 정지하거나 재생합니다. 아래 낱장을 누르면 그 위치에서 멈춥니다. 처음에는 A04를 표시합니다.
3. **산책 시작**을 누르면 주 화면 오른쪽 아래에 투명 창이 생깁니다. 클릭은 아래 창으로 전달됩니다. 1.2초 쉬고 6.6초 동안 걸으며 왕복합니다.
4. **산책 종료**로 걷기를 끝냅니다. 산책 중 뷰어를 닫으면 산책은 계속됩니다. 알림 영역에서 로봇 아이콘을 두 번 클릭하면 뷰어가 열립니다. 아이콘을 우클릭해 **산책 종료**를 누르면 숨긴 뷰어도 함께 닫힙니다.

## 내 캐릭터 연결

1. **캐릭터 연결**을 누른 뒤 본인의 NEXON Open API 키만 입력합니다. **키 파일 열기…**로 기존 `nexon_api_key.txt`를 선택해도 됩니다. 키를 파일로 저장하거나 채팅에 붙여 넣을 필요가 없습니다.
2. **캐릭터 목록 불러오기**를 누릅니다. 이 키에 연결된 모든 메이플스토리 계정의 목록을 한 번에 받아 같은 OCID를 한 명으로 처리합니다. 레벨이 높은 순으로 10명까지 표시하며 동점은 이름, 월드 순으로 정렬합니다. 보유 캐릭터가 10명 미만이면 모두 표시합니다.
3. 레벨, 캐릭터명, 월드, 직업을 확인한 다음 원하는 행을 더블클릭하거나 한 번 클릭하고 **선택한 캐릭터로 시작**을 누릅니다. 그때 선택한 한 명의 기본 정보와 이미지를 조회합니다. 이름이나 월드가 목록과 다르면 중단합니다.
4. **캐릭터 변경**을 누르면 같은 실행 중에는 입력한 키를 다시 묻지 않고 목록을 보여 줍니다. 새로 조회하려면 **다른 키 입력**을 누르세요. **오프라인 샘플**로 돌아가면 앱에서 사용 중인 키와 목록을 해제합니다. 캐릭터를 전환하면 이전 산책이 종료됩니다.

기존 연동 폴더나 `watched_characters.json`은 필요하지 않습니다.

- 키는 넥슨의 [캐릭터 목록](https://openapi.nexon.com/ko/support/notice/2580334/) 및 선택한 캐릭터의 기본 정보 요청에만 사용합니다. 외형 이미지는 키 없이 순차 요청합니다. 앱은 입력한 키, 목록, 수신 이미지를 파일에 기록하지 않습니다.
- 이미지가 누락되면 목록에 느낌표가 표시됩니다. 연속 연결 오류 3회 또는 요청 한도 도달 시 요청을 중단합니다. 연결이 회복되면 미수신 동작에서 **다시 시도**를 누르세요. 산책에는 서로 다르고 투명 배경이 있는 7장이 필요합니다.

## 실행 옵션

| 명령 | 동작 |
| --- | --- |
| `.\MapleAvatar.exe --connect` | 키 입력창을 바로 열기 |
| `.\MapleAvatar.exe --connect --walk` | 직접 선택한 캐릭터로 산책만 시작 |
| `.\MapleAvatar.exe --sample` | 오프라인 샘플 실행 |
| `.\MapleAvatar.exe --walk` | 샘플 7장 준비 후 산책만 표시 |
| `.\MapleAvatar.exe --sample --walk` | 오프라인 산책 |
| `.\MapleAvatar.exe --verify` | 오프라인 뷰어 기동 검사 후 자동 종료 |
| `.\MapleAvatar.exe --verify --walk` | 오프라인 산책 기동 검사 후 자동 종료 |

## 소스에서 빌드 및 검사

Windows와 .NET 8 또는 9 SDK를 준비하고 이 폴더의 PowerShell에서 실행합니다. 별도 패키지는 사용하지 않습니다.

```powershell
dotnet build .\AvatarDemo.csproj -c Release
dotnet run --project .\Tests -c Release
dotnet publish .\AvatarDemo.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:EnableSingleFileAnalyzer=false -p:DebugType=None -p:IncludeSourceRevisionInInformationalVersion=false
```

두 번째 명령은 창을 표시하지 않고 재생 규칙, PNG 처리, 여러 계정의 모의 응답, 임시 시험용 키 파일, 42개 동작의 선택 글자색을 검사합니다. 가상 시간으로 한 바퀴를 진행해 모든 프레임 위치를 거치고 A04로 돌아오는지도 검사합니다. 실제 키를 읽거나 넥슨에 요청하지 않습니다.

세 번째 명령은 `bin\Release\net8.0-windows\win-x64\publish`에 .NET 8 데스크톱 런타임을 사용하는 단일 EXE를 만듭니다. 배포 ZIP에는 이 EXE만 포함합니다.

### 선택 검사 · 실제 창 사용

`dotnet run --project .\Tests -c Release -- --desktop`은 샘플 창을 열어 모의 키 입력과 캐릭터 선택, 113개 프레임 개별 렌더링, 아래 테스트 창에 대한 히트 테스트, 작업 표시줄 회피와 양방향 이동을 검사합니다. 이 명령과 실행본의 `--verify` 옵션은 모두 화면에 창을 띄웁니다. 실제 캐릭터로 전체 자동 순환을 검증하려면 별도로 A04부터 한 바퀴를 관찰해야 합니다.

Data based on NEXON Open API
