# macOS 소스 빌드

저장소 최상위 폴더에서 시작합니다. 1.21.0부터 시작할 때 한 번 새 버전을 확인합니다. Windows 폴더는 공용 엔진을 담고 있습니다. Mac/shared.py가 행동·만남·그림·캐시·설정·일정 등의 C# 파일을 읽습니다. Desktop, ClimbGuide, Frames에서 WPF 전용 부분을 분리합니다. Mac/Core가 AppKit에 맞춘 화면, 포인터, 시간, 이미지, 샘플·연결 처리를 담당합니다. Native는 SwiftUI 설정 화면과 AppKit 오버레이, 메뉴 및 키체인 연결을 담당합니다.

Apple Silicon Mac과 Swift 5 호환 컴파일러, macOS 15 이상 SDK, Python 3, arm64 .NET SDK 8.0.428 및 함께 제공되는 런타임 8.0.34로 빌드합니다. SDK 설치 위치가 PATH에 없으면 해당 디렉터리를 DOTNET_ROOT로 지정하세요. 빌드 스크립트는 외부 패키지를 내려받지 않습니다.

~~~bash
cd Mac
./test.sh
./build.sh
/opt/homebrew/bin/python3 -B Checks/Compare.py "../stage/메이플 펫.app" --settings
/opt/homebrew/bin/python3 -B Checks/Compare.py "../stage/메이플 펫.app" --pointer
"../stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --sample-check --pair --walk
~~~

위의 --settings 검사는 임시 폴더에서 샘플 두 명의 걷기·점프·밧줄과 사다리·생활 행동 1,296가지 조합을 적용하고 설정을 다시 불러옵니다. --pointer는 일반 빌드의 좌클릭, 드래그, 비행 중 클릭, 우클릭에서 캐릭터 전환, 오래된 메뉴의 무효화와 모의 완료 명령 차단을 확인합니다. 예시 경로는 이 Mac에서 검사한 Homebrew arm64 Python입니다. /usr/bin/python3는 이 환경에서 앱의 .NET 런타임을 불러올 때 종료됐습니다. 이 검사는 선택 사항이며 앱을 실행하는 데 Python이 필요하지 않습니다.

기본 빌드에는 화면 녹화 기능이 없습니다. --sample 은 메모리 안에서만 설정을 유지하고 계정 연결을 비활성화합니다. 일반 실행 시 GitHub에서 최신 버전 정보를 한 번 확인합니다. 샘플 실행과 자동 검사에서는 시작할 때 조회하지 않습니다. 설치 파일은 **업데이트**를 눌러야 내려받습니다. --pair 는 샘플 두 명, --walk 는 설정 창 숨김, --sample-check 는 12초 후 표시 여부와 측정값을 출력하고 종료합니다. 진단용 인수 없이 실행하면 설정을 저장합니다.

시험용 빌드는 별도 폴더에 만들 수 있습니다. 녹화는 macOS 15 이상에서만 사용하며 본인 프로세스의 창만 포함합니다. 화면에 시험용 풍경 창이 나타납니다. 소리와 커서는 기록하지 않습니다. QA에서는 입력이 끊겨도 산책이 계속되도록 무입력 시간을 0으로 주며, --profile은 중간에 61초 무입력에 해당하는 상태와 산책 중지도 시험합니다. --inspect 는 설정 화면과 인원 전환을 자동 시험하고 --drag 는 오버레이에 합성 NSEvent를 전달합니다. --life 는 샘플의 설정만 바꾸며 장면별 값을 화면에 표시합니다. 처음 30초에는 민트의 걷기를 끄고, 30초부터 두 명 모두 걷기를 높입니다. 64초부터 보라도 생활 행동을 켜고 두 명 모두 점프·등반을 높입니다. 파일 이름은 겹치지 않도록 새 경로를 사용하세요.

숙제 검사는 샘플만 사용합니다. `--home-check`는 창과 오버레이에 앱 내부 마우스·키 이벤트를 전달하고 보라 로봇의 마지막 일일 퀘스트만 모의 완료로 바꿉니다. `--home-edges`는 드래그와 중지·교체, 입력 통과 및 화면 경계를 점검합니다. `--home-layout`은 조회 중·실패 등 합성 자료를 실제 앱 크기로 표시합니다. `--home-switches`는 캐릭터 선택 버튼을 번갈아 48번 누릅니다. 로그에서 `HOME FAIL`이 없는지와 `home-verdict 1 true true true`를 확인합니다. --home-platform은 같은 위치에서 투명한 보조 창과 보이는 창에 번갈아 놓고, 메뉴를 연 채 발판이 사라지는 경우를 검사합니다. 녹화와 모의 완료 명령은 QA 빌드 전용입니다.

QA에서 아래 트레이 검사는 오프라인 샘플 두 명으로 시작합니다. 앱 자체의 설정 화면과 알림을 PNG로 저장합니다. 12초 자동 닫기를 검사할 때 마우스를 알림 밖에 두세요. 닫기와 트레이 모드, 다시 보지 않기, 메뉴에서 알림 복원, 다시 열기와 산책 유지 등 14개 항목의 결과가 모두 PASS인지 확인하세요.

QA에서 `--qa 11 --landing`은 오프라인 샘플 한 명과 시험 창에만 모의 입력을 전달합니다. `landing release`, `landing follow`, `landing recover`, `landing window`가 모두 `true`인지 확인하세요. 순서대로 창 위에 놓기, 창 따라가기, 창을 숨긴 후 바닥으로 복귀하기, 창을 발밑으로 옮겨 올려놓기입니다.

QA에서 `--qa 15 --tap-check`와 출력 경로를 지정하면 오프라인 샘플에 세 성격을 차례로 적용합니다. 반응마다 AppKit 클릭 이벤트를 여섯 번 더 보냅니다. 로그에 `FAIL`이 없고 `tap released`가 세 번, 각각 표정 한 개와 `repeated 6`이 나오는지 확인하세요. `--qa 27`로 늘리면 같은 성격으로 세 번 더 검사합니다. `--record`를 경로 앞에 추가하면 앱 창과 확대 화면을 녹화합니다.

QA에서 --story --two는 생활 행동을 5로, 걷기와 점프, 등반은 3으로 설정합니다. 상단에는 두 캐릭터의 실제 출력 그림, 호기심과 피로를 확대 표시합니다. 21초와 53초에 시험용 창을 열고 82초와 102초에 치웁니다. 산책 경로와 동작은 앱이 자율적으로 정합니다.

--story --two --tempo는 생활 행동 2, 걷기·점프·등반 3으로 시작합니다. 산책 설정을 4초 동안 연 다음 평소의 걷기 그림 속도를 두 캐릭터별로 표시합니다. 표시 숫자는 기기 화면의 주사율이 아니라 캐릭터가 사용하는 걷기 프레임 속도입니다. 기준 8 FPS로 시작해서 22초에 6 FPS, 41초에 10 FPS, 60초에 8 FPS로 바꿉니다. 63초와 75초에 창을 띄우고 93초와 102초에 치웁니다. --tempo-ui는 인원과 설정을 바꿔 봅니다. 두 시험 모두 샘플 모드에서만 실행합니다.

~~~bash
BUILD="$PWD/../qa-stage" FLAGS=-DQA ./build.sh
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 23 --tray-check "$PWD/tray"
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 11 --landing "$PWD/landing"
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 15 --tap-check --record "$PWD/taps"
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 30 --home-check --record "$PWD/tasks"
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 19 --home-platform --record "$PWD/ledge"
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 11 --home-edges "$PWD/task-edges"
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 7 --home-layout "$PWD/task-layout"
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 16 --home-switches "$PWD/switches"
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 7 --tempo-ui "$PWD/controls"
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 23 --tray-check "$PWD/tray"
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 110 --record --story --two --tempo "$PWD/evening"
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 23 --tray-check "$PWD/tray"
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 114 --record --story --two "$PWD/story-test"
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 94 --record --life "$PWD/life-test"
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 43 --profile "$PWD/metrics"
~~~

Checks/CoreTests는 기존 Windows 이동·만남 검사를 공용 행동 코드와 Mac 호환 계층에서 다시 실행합니다. 전체 WPF 검사나 실제 온라인 연동 결과와 구분합니다. .NET 런타임 고지와 라이선스는 앱 내부 Contents/Resources/Runtime에 있습니다.

## 업데이트 검증

시험 빌드에서 다음 명령은 GitHub의 공개 버전 정보만 확인합니다. 창을 숨기기 전과 다시 연 뒤의 화면을 각각 저장합니다.

~~~bash
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 12 --badge-check "$PWD/notice"
~~~

빌드는 설치 도구도 앱 안에 서명해 넣습니다. 시험 빌드의 별도 사본에서만 아래 명령을 사용하세요. 업데이트 버튼과 같은 동작을 실행하며, 더 높은 정식 버전이 있으면 시험 앱 자체를 교체하고 재시작합니다. 실계정은 사용하지 않습니다.

~~~bash
"../qa-stage/메이플 펫.app/Contents/MacOS/MapleAvatar" --qa 25 --update-check "$PWD/release"
~~~

[버전과 배포 ZIP 규칙](../UPDATES.md)

## 행동 비교

맥 앱의 실제 PetCore와 내장 런타임을 읽는 비교 검사입니다. Apple Silicon용 Python 3로 실행하세요. 신뢰하는 로컬 빌드에서만 실행하세요. 앱 두 개를 비교하려면 각 경로로 독립된 프로세스를 한 번씩 시작하세요. 앱은 샘플 모드로 초기화하고 설정을 디스크에 저장하지 않습니다. 각 실행의 무작위 선택은 달라집니다.

~~~bash
/opt/homebrew/bin/python3 -B Checks/Compare.py "../stage/메이플 펫.app" > run.jsonl
/opt/homebrew/bin/python3 -B Checks/Compare.py "../stage/메이플 펫.app" --mirror > placement.jsonl
~~~

비교기는 초당 40회 시간을 갱신합니다. video는 설정 창에서 호수 창으로 5초 후 변경, open은 고정 창 하나, pair는 높이가 다른 두 창, empty는 창 없음, changing은 20초마다 다른 배치입니다. --mirror는 앞뒤 순서를 바꾸는 조건을 포함합니다. --two를 QA 녹화 명령의 --record 다음에 넣으면 높이가 다른 실제 창 두 개를 띄웁니다. QA의 event는 시간, 캐릭터 번호, 이동 상태·행동·앉기 표시·인사·몸짓 그림·줄 종류·발판 번호 순서입니다.
