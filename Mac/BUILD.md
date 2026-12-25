# macOS 소스 빌드

저장소 최상위 폴더에서 시작합니다. 일반 실행 시 파트너 정식판 목록을 한 번 확인합니다. Windows 폴더는 공용 엔진을 담고 있습니다. Mac/shared.py가 행동·만남·그림·캐시·설정·일정 등의 C# 파일을 읽습니다. Desktop, ClimbGuide, Frames에서 WPF 전용 부분을 분리합니다. Mac/Core가 AppKit에 맞춘 화면, 포인터, 시간, 이미지, 샘플·연결 처리를 담당합니다. Native는 SwiftUI 설정 화면과 AppKit 오버레이, 메뉴 및 키체인 연결을 담당합니다.

Apple Silicon Mac과 Swift 5 호환 컴파일러, macOS 15 이상 SDK, Python 3, arm64 .NET SDK 8.0.428 및 함께 제공되는 런타임 8.0.34로 빌드합니다. SDK 설치 위치가 PATH에 없으면 해당 디렉터리를 DOTNET_ROOT로 지정하세요. 빌드 스크립트는 외부 패키지를 내려받지 않습니다.

~~~bash
cd Mac
./test.sh
./build.sh
/opt/homebrew/bin/python3 -B Checks/Compare.py "../stage/메이플 파트너.app" --settings
/opt/homebrew/bin/python3 -B Checks/Compare.py "../stage/메이플 파트너.app" --pointer
"../stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --sample-check --pair --walk
"../stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --sample-check --six --walk
~~~

위의 --settings 검사는 임시 폴더에서 샘플 두 명의 걷기·점프·밧줄과 사다리·생활 행동 1,296가지 조합을 적용하고 설정을 다시 불러옵니다. --pointer는 일반 빌드의 좌클릭, 드래그, 비행 중 클릭, 우클릭에서 캐릭터 전환, 오래된 메뉴의 무효화와 모의 완료 명령 차단을 확인합니다. 예시 경로는 이 Mac에서 검사한 Homebrew arm64 Python입니다. /usr/bin/python3는 이 환경에서 앱의 .NET 런타임을 불러올 때 종료됐습니다. 이 검사는 선택 사항이며 앱을 실행하는 데 Python이 필요하지 않습니다.

기본 빌드에는 화면 녹화 기능이 없습니다. --sample 은 메모리 안에서만 설정을 유지하고 계정 연결을 비활성화합니다. 일반 실행 시 GitHub에서 최신 버전 정보를 한 번 확인합니다. 샘플 실행과 자동 검사에서는 시작할 때 조회하지 않습니다. 기본은 빨간 점으로만 알립니다. 자동 업데이트를 켜면 일반 실행 시 새 버전을 내려받아 설치하고 다시 시작합니다. 샘플 인원은 `--sample --count N`으로 1∼6명을 지정합니다. `--pair`는 두 명, `--six`는 여섯 명, --walk 는 설정 창 숨김, --sample-check 는 12초 후 표시 여부와 측정값을 출력하고 종료합니다. 진단용 인수 없이 실행하면 설정을 저장합니다.

시험용 빌드는 별도 폴더에 만들 수 있습니다. 녹화는 macOS 15 이상에서만 사용하며 본인 프로세스의 창만 포함합니다. 화면에 시험용 풍경 창이 나타납니다. 소리와 커서는 기록하지 않습니다. QA에서는 입력이 끊겨도 산책이 계속되도록 무입력 시간을 0으로 주며, --profile은 중간에 61초 무입력에 해당하는 상태와 산책 중지도 시험합니다. --inspect 는 설정 화면과 인원 전환을 자동 시험하고 --drag 는 오버레이에 합성 NSEvent를 전달합니다. --life 는 샘플의 설정만 바꾸며 장면별 값을 화면에 표시합니다. 처음 30초에는 민트의 걷기를 끄고, 30초부터 두 명 모두 걷기를 높입니다. 64초부터 보라도 생활 행동을 켜고 두 명 모두 점프·등반을 높입니다. 파일 이름은 겹치지 않도록 새 경로를 사용하세요.

숙제 검사는 샘플만 사용합니다. `--home-check`는 창과 오버레이에 앱 내부 마우스·키 이벤트를 전달하고 보라 로봇의 마지막 일일 퀘스트만 모의 완료로 바꿉니다. `--home-edges`는 드래그와 중지·교체, 입력 통과 및 화면 경계를 점검합니다. `--home-layout`은 조회 중·실패 등 합성 자료를 실제 앱 크기로 표시합니다. `--home-switches`는 캐릭터 선택 버튼을 번갈아 48번 누릅니다. 로그에서 `HOME FAIL`이 없는지와 `home-verdict 1 true true true`를 확인합니다. --home-platform은 같은 위치에서 투명한 보조 창과 보이는 창에 번갈아 놓고, 메뉴를 연 채 발판이 사라지는 경우를 검사합니다. 녹화와 모의 완료 명령은 QA 빌드 전용입니다.

QA에서 `--qa 24 --six-check`는 합성 명단과 샘플로 여섯 명 선택, 산책, 모든 캐릭터의 공통 설정를 확인합니다.

- `--qa 24 --activity-menu`로 캐릭터 주변의 다섯 활동 이모지, 현재 선택의 노란 불빛, 메이플 하위 메뉴, 키보드, 숙제 전환을 확인합니다. 명령 뒤에는 결과 파일의 접두 경로를 지정합니다.
- `--qa 5 --peer-order`는 샘플 패널의 실제 순서를 조회해 인사 중인 두 명과 말풍선, 스쳐 가는 캐릭터, 잡고 있는 캐릭터의 순서와 인사 뒤 복원을 확인합니다.
- `--qa 24 --house-visit`는 집에 캐릭터를 놓고 자리를 바꾼 뒤 다시 꺼내며, 창 가림과 숨긴 집, 다른 활동 중의 입력을 점검합니다.
- `--qa 32 --activity-menu --indoor-menu`는 위 메뉴 검사에 실내 좌석에서의 우클릭과 배치 검사를 추가합니다.
- `--qa 20 --room-controls`는 집 우클릭, 드래그, 화면 경계, 크기 변경, 네 시간대의 그림과 입력 판정을 검사합니다.
- `--qa 24 --day-check`는 앱이 만든 두 창으로 대상 전환, 가려진 곳의 클릭 차단, 위치 변경과 집 가림을 확인합니다. 게임이나 웹페이지에 연결하지 않습니다.
- `--settings`의 이전 활동 값 조합은 호환 검사에 사용합니다. 실제 설정은 캐릭터 전체에 적용합니다. 이전 캐릭터별 활동 값은 파일에 보존하되 다시 실행하면 자동 행동을 사용합니다.

QA에서 아래 트레이 검사는 오프라인 샘플 두 명으로 시작합니다. 앱 자체의 설정 화면과 알림을 PNG로 저장합니다. 자동 검사에서는 포인터가 알림 밖에 있다고 가정해 12초 뒤 닫히는지 확인합니다. 실제 마우스 위치는 읽지 않습니다. 닫기와 트레이 모드, 다시 보지 않기, 메뉴에서 알림 복원, 다시 열기와 산책 유지 등 14개 항목의 결과가 모두 PASS인지 확인하세요.

QA에서 `--qa 11 --landing`은 오프라인 샘플 한 명과 시험 창에만 모의 입력을 전달합니다. `landing release`, `landing follow`, `landing recover`, `landing window`가 모두 `true`인지 확인하세요. 순서대로 창 위에 놓기, 창 따라가기, 창을 숨긴 후 바닥으로 복귀하기, 창을 발밑으로 옮겨 올려놓기입니다.

QA에서 `--qa 9 --window-check`는 가상의 앱 목록과 앱 자체의 호수 창으로 창 블랙리스트를 검사합니다. 화면에서 직접 창과 앱을 제외하고 해제한 뒤 다시 발판으로 인식하는지 확인합니다. 임시 파일로 두 옵션과 앱만 복원되는지, 이전 설정에 새 옵션이 없을 때도 기본값이 켜지고 해제 후 다시 읽으면 꺼져 있는지 확인합니다. 로그에 `window-check FAIL`이 없고 `window-verdict true`가 표시되어야 합니다. 출력 경로 앞에 `--light`를 추가하면 밝은 모드도 확인할 수 있습니다.

QA에서 `--qa 9 --presence-check`는 가상 캐릭터만 사용합니다. 플레이 중인 캐릭터를 직접 지정하거나 바꾸고 해제할 때 가장 높은 레벨의 후보로 교체되는지, 후보가 없으면 그 자리만 대기하는지, 원래 선택과 산책 중지 상태가 복원되는지 확인합니다. 실제 게임 창이나 API 키는 필요하지 않습니다. 빌드할 때 `FLAGS='-D QA'`의 공백을 유지해야 Swift와 공용 엔진 양쪽에 QA 기능이 켜집니다. 로그에 `PRESENCE PASS`가 13개이고 `PRESENCE FAIL`이 없어야 합니다. 아래 예시에서는 준비, 직접 지정, 지정 변경, 대기, 해제 후의 화면을 각각 `presence.ready.png`, `presence.manual.png`, `presence.changed.png`, `presence.waiting.png`, `presence.restored.png`에 저장합니다.

QA에서 `--qa 24 --active-window`는 앱이 만든 창 두 개와 설정 창을 사용하고 전면 앱의 식별자만 모의로 전달합니다. 활성 창에 캐릭터와 말풍선이 겹치지 않는지, 메뉴가 들어갈 빈 공간을 찾는지, 활성 창이 뒤쪽 발판을 가리는지, 같은 앱의 드러난 다른 창에는 착지할 수 있는지 확인합니다. 발판을 활성화하면 펫이 내려오고 다른 창으로 전환하면 끌어내림에 따른 제한 없이 다시 올라가는지 검사합니다. `active-window FAIL`이 없고 `active-window verdict true`가 표시되어야 합니다.

QA에서 `--qa 15 --check-rhythm`은 가상 화면과 오프라인 샘플, 25 ms 간격의 모의 시각을 사용합니다. 입력 간격이 0초, 4초, 15초, 59초일 때 걷는 시간과 이동 거리를 비교하고 4초 조건에서 같은 값을 250 ms씩 유지해 다시 검사합니다. 60초 휴식, 120초 졸기, 다시 움직이기와 생활 행동 끄기도 확인합니다.

구석에 앉은 두 샘플의 위치와 발 모양, 얼굴이 탭과 졸기 전후에도 맞게 표시되는지 앱 내부 그림으로 대조합니다. 세 관계에서 표정을 여섯 번 번갈아 주고받는지도 확인합니다. 종료 코드가 0이고 `rhythm FAIL` 없이 `rhythm verdict true`가 표시되어야 합니다.

QA에서 `--qa 20 --game-cover`는 오프라인 샘플 두 명과 앱 자체의 시험 창으로 게임 가림을 검사합니다. 샘플 그림을 메모리에 그려 보이는 부분과 클릭 가능한 부분을 대조하고, 창 뒤로 걷기와 왕복 드래그, 창 이동과 숨김, 등반 차단을 껐을 때의 동작을 확인합니다. 화면을 촬영하거나 게임을 실행하지 않습니다. `game-cover FAIL`이 없고 `game-cover verdict true`가 표시되어야 합니다.

`--qa 24 --window-cover`는 일반 창이 샘플을 덮은 뒤 캐릭터가 스스로 빠져나오고, 같은 창 앞을 다시 걷는지 확인합니다. 시험 창을 클릭해 앞으로 가져오는 상황과 창을 다른 캐릭터로 옮기는 상황도 검사합니다. `window-cover FAIL`이 없고 `window-cover verdict true`가 표시되어야 합니다.

`--qa 16 --cover-max`는 설정을 꺼도 최대화한 창과 게임 창이 펫을 계속 가리는지 확인합니다. 최대화하지 않은 일반 창에서 양옆으로 나갈 수 없을 때만 설정에 따라 가림이 달라져야 합니다. 창을 줄이거나 닫았을 때의 위치도 검사합니다. 시험용 설정은 파일에 저장되지 않습니다. `cover-max FAIL`이 없고 `cover-max verdict true`가 표시되어야 합니다.

`--qa 18 --cover-excluded`는 창 하나를 제외할 때와 앱 전체를 제외할 때를 비교합니다. 펫이 같은 창을 두 번 지나도 가려지고 클릭이 통과하는지, 제외를 풀면 그 자리에서 다시 보이는지 확인합니다. `cover-excluded FAIL`이 없고 `cover-excluded verdict true`가 표시되어야 합니다.

`--qa 14 --cover-ledge`는 샘플 한 명을 좁은 창 위에 놓고 다른 한 명은 바닥에 둡니다. 같은 앱의 다른 일반 창이 발판 뒤에 있을 때 두 창이 겹치거나 떨어져 있어도 발판 위 펫이 보이고 클릭되는지 확인합니다. 같은 장면에서 그리기 순서만 바꿔 앞 창에 가린 부분은 클릭이 통과하고 발판이 앞으로 돌아오면 바로 복구되는지 검사합니다. 별도 가상 좌표로 공중 이동과 등반, 게임과 현재 활동에 지정한 창, 직접 제외한 창과 최대화한 창의 가림도 확인합니다. `cover-ledge PASS` 24건과 `cover-ledge verdict true`가 표시되어야 합니다.

QA에서 `--qa 12 --check-rising`은 앱이 만든 투명 패널 하나의 위치만 읽고 25 ms 간격의 모의 시각으로 검사합니다. 250 ms와 400 ms 동안 올라오는 윗선에 한 샘플의 발만 붙는지, 패널이 바닥에 살짝 드러난 채 멎거나 중간 위치가 생략되면 두 샘플 모두 바닥을 계속 걷는지 확인합니다. 처음부터 다 열린 패널 뒤에서 몸이 가려지는지, 상승 중 패널을 닫으면 캐릭터가 떨어져 착지한 뒤 다시 걷는지, 빠른 조회가 멈추는지도 검사합니다. `rising PASS` 여섯 건과 `rising verdict true`를 확인하세요. 실제 Dock과 시작 메뉴를 열거나 화면을 촬영하지 않습니다.

QA에서 `--qa 19 --pull-down`은 오프라인 샘플 두 명 중 먼저 창을 오르는 캐릭터를 앱 내부 마우스 이벤트로 끌어내립니다. `pull held`, `pull landed`, `pull resumed`가 모두 `true`이고 `pull unexpected return`이 없어야 합니다. `./test.sh`에서 60·180·300·600초의 경계와 마지막 끌어내림 이후 600초의 기록 만료, 같은 앱의 여러 창, 소유자 변경과 수동 배치를 모의 시각으로 따로 검사합니다.

QA에서 `--qa 15 --tap-check`와 출력 경로를 지정하면 오프라인 샘플에 세 성격을 차례로 적용합니다. 반응마다 AppKit 클릭 이벤트를 여섯 번 더 보냅니다. 로그에 `FAIL`이 없고 `tap released`가 세 번, 각각 표정 한 개와 `repeated 6`이 나오는지 확인하세요. `--qa 27`로 늘리면 같은 성격으로 세 번 더 검사합니다. `--record`를 경로 앞에 추가하면 앱 창과 확대 화면을 녹화합니다.

QA에서 --story --two는 생활 행동을 5로, 걷기와 점프, 등반은 3으로 설정합니다. 상단에는 두 캐릭터의 실제 출력 그림, 호기심과 피로를 확대 표시합니다. 21초와 53초에 시험용 창을 열고 82초와 102초에 치웁니다. 산책 경로와 동작은 앱이 자율적으로 정합니다.

--story --two --tempo는 생활 행동 2, 걷기·점프·등반 3으로 시작합니다. 산책 설정을 4초 동안 연 다음 평소의 걷기 그림 속도를 두 캐릭터별로 표시합니다. 표시 숫자는 기기 화면의 주사율이 아니라 캐릭터가 사용하는 걷기 프레임 속도입니다. 기준 8 FPS로 시작해서 22초에 6 FPS, 41초에 10 FPS, 60초에 8 FPS로 바꿉니다. 63초와 75초에 창을 띄우고 93초와 102초에 치웁니다. --tempo-ui는 인원과 설정을 바꿔 봅니다. 두 시험 모두 샘플 모드에서만 실행합니다.

~~~bash
BUILD="$PWD/../qa-stage" FLAGS='-D QA' ./build.sh
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 23 --tray-check "$PWD/tray"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 11 --landing "$PWD/landing"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 9 --window-check "$PWD/window"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 9 --presence-check "$PWD/presence"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 24 --active-window "$PWD/active-window"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 15 --check-rhythm "$PWD/check-rhythm"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 20 --game-cover "$PWD/game-cover"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 24 --window-cover "$PWD/window-cover"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 16 --cover-max "$PWD/cover-max"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 18 --cover-excluded "$PWD/cover-excluded"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 14 --cover-ledge "$PWD/cover-ledge"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 12 --check-rising "$PWD/rising"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 19 --pull-down "$PWD/pull"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 15 --tap-check --record "$PWD/taps"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 30 --home-check --record "$PWD/tasks"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 19 --home-platform --record "$PWD/ledge"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 11 --home-edges "$PWD/task-edges"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 7 --home-layout "$PWD/task-layout"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 16 --home-switches "$PWD/switches"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 7 --tempo-ui "$PWD/controls"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 23 --tray-check "$PWD/tray"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 110 --record --story --two --tempo "$PWD/evening"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 23 --tray-check "$PWD/tray"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 114 --record --story --two "$PWD/story-test"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 94 --record --life "$PWD/life-test"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 43 --profile "$PWD/metrics"
~~~

Checks/CoreTests는 기존 Windows 이동·만남 검사를 공용 행동 코드와 Mac 호환 계층에서 다시 실행합니다. 전체 WPF 검사나 실제 온라인 연동 결과와 구분합니다. .NET 런타임 고지와 라이선스는 앱 내부 Contents/Resources/Runtime에 있습니다.

공용 엔진의 `seated-expressions` 검사는 자발적으로 앉은 샘플을 누르는 순간부터 표정이 끝날 때까지 매 프레임 중심과 발 높이, 앉은 그림이 유지되는지 대조합니다. 우클릭, 숙제 완료, 인사, 그림 도착 지연과 무효화, 드래그와 낙하, 생활 행동 해제도 확인합니다. `seated-faces`는 앉은 그림의 중복과 오류, 재시도, 요청 취소를 검사합니다. 두 검사 모두 `./test.sh`에 포함됩니다.

## 업데이트 검증

시험 빌드에서 다음 명령은 GitHub의 공개 버전 정보만 확인합니다. 창을 숨기기 전과 다시 연 뒤의 화면을 각각 저장합니다.

~~~bash
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 12 --badge-check "$PWD/notice"
~~~

빌드는 설치 도구도 앱 안에 서명해 넣습니다. 시험 빌드의 별도 사본에서만 아래 명령을 사용하세요. 업데이트 버튼과 같은 동작을 실행하며, 더 높은 정식 버전이 있으면 시험 앱 자체를 교체하고 재시작합니다. 실계정은 사용하지 않습니다.

~~~bash
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 25 --update-check "$PWD/release"
~~~

[버전과 배포 ZIP 규칙](../UPDATES.md)

## 행동 비교

맥 앱의 실제 PetCore와 내장 런타임을 읽는 비교 검사입니다. Apple Silicon용 Python 3로 실행하세요. 신뢰하는 로컬 빌드에서만 실행하세요. 앱 두 개를 비교하려면 각 경로로 독립된 프로세스를 한 번씩 시작하세요. 앱은 샘플 모드로 초기화하고 설정을 디스크에 저장하지 않습니다. 각 실행의 무작위 선택은 달라집니다.

~~~bash
/opt/homebrew/bin/python3 -B Checks/Compare.py "../stage/메이플 파트너.app" > run.jsonl
/opt/homebrew/bin/python3 -B Checks/Compare.py "../stage/메이플 파트너.app" --mirror > placement.jsonl
~~~

비교기는 초당 40회 시간을 갱신합니다. video는 설정 창에서 호수 창으로 5초 후 변경, open은 고정 창 하나, pair는 높이가 다른 두 창, empty는 창 없음, changing은 20초마다 다른 배치입니다. --mirror는 앞뒤 순서를 바꾸는 조건을 포함합니다. --two를 QA 녹화 명령의 --record 다음에 넣으면 높이가 다른 실제 창 두 개를 띄웁니다. QA의 event는 시간, 캐릭터 번호, 이동 상태·행동·앉기 표시·인사·몸짓 그림·줄 종류·발판 번호 순서입니다.
