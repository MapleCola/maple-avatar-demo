# 메이플 파트너 0.24.0 macOS 빌드와 검사

저장소 최상위 폴더에서 시작합니다. 일반 빌드의 기본 출력은 `stage/메이플 파트너.app`입니다. 시험용 빌드는 별도 폴더에 두세요.

`Windows` 폴더에 공용 엔진이 있습니다. `Mac/shared.py`가 행동·만남·그림·캐시·설정·일정 등의 C# 파일을 읽고 Desktop, ClimbGuide, Frames에서 WPF 전용 부분을 분리합니다. `Mac/Core`는 AppKit에 맞춘 화면·포인터·시간·그림·샘플 및 계정 연결을, `Mac/Native`는 SwiftUI 설정 화면과 AppKit 오버레이·메뉴·키체인 연결을 담당합니다.

Apple Silicon Mac과 Swift 5 호환 컴파일러, macOS 15 이상 SDK, Python 3, arm64 .NET SDK 8.0.428 및 런타임 8.0.34가 필요합니다. `dotnet`이 `PATH`에 없으면 SDK 디렉터리를 `DOTNET_ROOT`로 지정하세요. 앱 실행 대상은 macOS 14.4 이상입니다. 아래 명령은 `BUILD`와 `FLAGS`가 설정되지 않은 셸을 기준으로 합니다.

~~~bash
cd Mac
./test.sh
./build.sh
/opt/homebrew/bin/python3 -B Checks/Compare.py "../stage/메이플 파트너.app" --settings
/opt/homebrew/bin/python3 -B Checks/Compare.py "../stage/메이플 파트너.app" --pointer
"../stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --sample-check --pair --walk
"../stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --sample-check --six --walk
~~~

`--settings` 검사는 임시 폴더에서 샘플 두 명의 걷기·점프·등반·생활 행동 설정 1,296가지 조합을 적용하고 다시 불러옵니다. `--pointer`는 좌클릭과 드래그, 비행 중 클릭, 우클릭으로 캐릭터 전환, 이전 메뉴 무효화와 모의 완료 명령 차단을 확인합니다. `Compare.py`에는 arm64 Python 3가 필요합니다. 예시의 Homebrew 경로를 설치 환경에 맞게 바꾸세요. 앱을 실행할 때는 Python이 필요하지 않습니다.

## 실행 방식과 확인 범위

| 실행 방법 | 창과 입력 | 설정과 연결 |
| --- | --- | --- |
| 일반 실행 | 실제 바탕화면과 창, 실제 입력 간격 | 설정을 저장합니다. 시작 시 GitHub 정식판 목록을 한 번 확인합니다. 계정 자동 연결을 켜 뒀다면 저장한 키로 목록을 조회합니다. |
| `--sample --count 2` | 실제 바탕화면과 창, 실제 입력 간격 | 샘플 두 명을 사용합니다. 설정은 실행 중에만 유지하며 계정 연결과 시작 시 업데이트 확인을 건너뜁니다. |
| `--sample-check --six --walk` | 모의 창 배치와 입력 간격 | 샘플 여섯 명의 표시 상태를 검사한 뒤 약 12초 후 종료합니다. |
| `--qa`와 장면별 옵션 | 시험용 빌드에만 있는 모의 장면과 앱 내부 입력 | 별도 검사 자료를 지정하지 않으면 샘플을 씁니다. 아래 업데이트 검사는 GitHub에 연결합니다. |

`--sample`만 주면 한 명, `--sample --pair`는 두 명, `--sample --six`는 여섯 명입니다. `--sample --count N`으로 1∼6명을 지정할 수 있습니다. `--walk`는 설정 창을 숨깁니다. `--pair` 또는 `--walk`만 지정하면 일반 실행으로 시작하므로 저장된 계정 연결과 업데이트 확인이 동작할 수 있습니다.

`sample-check PASS`는 요청한 인원과 표시 창 수가 일치하고, 각 샘플에 그림이 7장 이상 준비됐으며, 창과 캐릭터의 식별 정보가 맞고 오류가 없다는 뜻입니다. 실제 바탕화면에서 걸은 거리나 전체 동작 목록까지 판정하지 않습니다. 실제 산책은 `--sample --count 2`로 실행해 마우스를 움직인 뒤 빈 공간에서 관찰하세요. 60초 동안 입력이 없으면 쉬고 120초가 지나면 졸기 시작합니다. 가려진 상태와 이동 중인 상태를 구별하려면 다른 창을 옮겨 몸이 보이게 하세요.

## 자동 산책 오프라인 검사

`Mac` 폴더에서 시험용 앱을 따로 빌드합니다. `FLAGS='-D QA'`의 공백을 유지하세요. 현재 소스의 일반 빌드에 `--qa`를 주면 계정 연결과 업데이트 조회 전에 종료합니다(종료 코드 64).

~~~bash
BUILD="$PWD/../qa-stage" FLAGS='-D QA' ./build.sh
qa="../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar"
out="$(mktemp -d)"
echo "$out"
"$qa" --qa 14 --pass-through "$out/pass" | tee "$out/pass.log"
"$qa" --qa 5 --peer-order "$out/order" | tee "$out/order.log"
"$qa" --qa 24 --ledge-friends --count 2 "$out/ledge" | tee "$out/ledge.log"
"$qa" --qa 24 --ledge-friends --count 2 --ledge-look "$out/look" | tee "$out/look.log"
"$qa" --qa 30 --mode-scene video --count 6 "$out/video" | tee "$out/video.log"
"$qa" --qa 22 --mode-scene hunt --count 2 --greet-start "$out/hunt-pair" | tee "$out/hunt-pair.log"
"$qa" --qa 28 --pointer-play --count 1 "$out/pointer" | tee "$out/pointer.log"
"$qa" --qa 12 --pointer-play --pointer-work --count 1 "$out/pointer-work" | tee "$out/pointer-work.log"
"$qa" --qa 14 --friendly-round "$out/round" | tee "$out/round.log"
"$qa" --qa 16 --friendly-round --friendly-brief --count 2 "$out/brief" | tee "$out/brief.log"
"$qa" --qa 75 --friendly-round --friendly-reunion --count 2 "$out/reunion" | tee "$out/reunion.log"
~~~

각 명령은 샘플 로봇과 앱이 만든 창을 사용합니다. 한 번에 한 장면만 실행하세요. 마지막 인수는 출력 파일의 접두 경로입니다. 다른 조건을 시험할 때는 이 경로와 로그 이름을 바꾸고, 추가 옵션은 경로 앞에 넣으세요.

| 검사 | 확인할 동작과 추가 옵션 |
| --- | --- |
| `--pass-through` | 생활 행동·점프·등반을 끈 두 명이 앞뒤 순서를 유지하며 불투명한 몸 부분까지 겹친 뒤 좌우가 바뀝니다. 겹친 지점에서 AppKit이 찾은 앞 창에만 앱 내부 좌우 클릭을 보내 `front [7, 31] rear []`를 확인합니다. |
| `--peer-order` | 여섯 패널의 순서를 조회해 일반 교차, 인사하는 쌍, 직접 잡은 한 명의 우선순위와 놓은 뒤 복원을 확인합니다. |
| `--ledge-friends` | 작업 영역이 940 × 430포인트 이상이어야 합니다. 앞 창을 줄이면 뒤 창에 먼저 오른 한 명이 친구에게 착지할 자리를 내줍니다. `--count 1`은 혼자 탐색하고 `--count 6`은 여섯 명 중 둘이 만납니다. 두 명일 때 `--ledge-watch`는 아래에서 구경하기, `--ledge-narrow`는 한 명만 설 폭, `--ledge-miss`는 지나치기, `--ledge-cover`와 `--ledge-close`는 가리거나 닫아서 초대를 취소하는 경우입니다. |
| `--ledge-friends --count 2 --ledge-look` | 창턱 위와 아래에서 잠깐 마주 본 뒤 다시 뛰지 않고 헤어질 수 있는지 살핍니다. |
| `--mode-scene video --count 6` | 영상 대신 앱 자체의 창을 사용합니다. 그 창을 일부 가렸다가 전부 가리고 다시 드러냅니다. |
| `--mode-scene hunt --count 2 --greet-start` | 재획 중 두 명이 마주칠 조건을 마련합니다. 실제로 인사하고 몸짓을 주고받았는지는 로그와 화면을 함께 확인합니다. |
| `--pointer-play` | 앱 안에서 포인터를 움직입니다. 높은 곳을 향해 같은 얼굴로 2∼3번 뛰고 멈추는지, 낮은 위치의 포인터 쪽으로 반응하는지, 모의 게임 창 위에서는 반응을 멈추고 빠르게 스치면 움찔하는지 확인합니다. |
| `--pointer-play --pointer-work` | 글쓰기 창과 입력을 모의합니다. 입력 중에는 접근을 미루고, 입력이 멈추면 같은 포인터에 다가가는지 확인합니다. `pointer-work verdict true`와 `pointer-play verdict true`가 모두 나와야 합니다. |
| `--friendly-round` | 두 손 이모지가 동시에 그려지고 결과에 맞는 표정이 나오는지 확인합니다. `--friendly-chat`으로 두 명이 번갈아 대답하는지, `--friendly-cover`로 한 손이 가려지면 두 손을 모두 숨기고 판정을 취소하는지, `--friendly-drag`로 놀이를 중단하고 직접 옮긴 자리에 남는지 검사합니다. |
| `--friendly-round --friendly-brief` | 손을 내기 전에 시험 창으로 한 명의 몸을 약 0.5초 가립니다. `brief cover lifted` 뒤에 처음 고른 손을 함께 내고 그 결과에 맞는 표정을 짓는지 확인합니다. 한 판에서 가림을 기다리는 한도는 총 1.2초입니다. |
| `--friendly-round --friendly-reunion` | 손을 낸 직후 한 명을 직접 옮겼다가 곧바로 만나도 이전 손과 승패가 되살아나지 않는지 확인합니다. 실제 30초가 지나고 두 명 모두 여유가 생기면 다시 떨어졌다 만나게 합니다. 새 만남과 추첨을 확인한 뒤 시험에서 수다로 응하는 상황을 지정합니다. |

`--mode-scene`에는 작업 영역 940 × 500포인트 이상과 `--count 1`, `--count 2`, `--count 6` 중 하나가 필요합니다. 앞의 `--qa` 뒤에 실행 시간을 초 단위로 넣으세요. 평소 산책 `free`는 65초, 일 `work`는 22초, 게임 `game`은 24초, 보스 `boss`는 16초, 재획 `hunt`는 22초, 휴식 `rest`는 36초, 유튜브 `video`는 30초를 권장합니다. `--greet-start`는 재획 두 명에만 쓸 수 있습니다. 게임과 영상은 시험 창으로, 작업 중 입력은 마지막 입력 후 경과 시간으로 모의합니다.

모드별 로그는 `Mac` 폴더에서 `python3 Checks/InspectModeScene.py "$out/video.log" "$out/hunt-pair.log"`로 비교하세요. 녹화한 장면만 검사할 때는 `--record`를 붙여 녹화 시작과 종료, 같은 이름의 MP4 파일이 있는지도 확인하세요. 각 단계에서 화면에 나온 파트너와 동작을 정리하는 검사입니다. 영상을 직접 살펴야 움직임의 자연스러움까지 판단할 수 있습니다.

`--pointer-work`는 시험 창이 접근 경로를 막지 않는 상태에서 시작하세요. 입력이 이어지는 동안 접근을 미루고 멈춘 뒤 같은 지점에 다가가는지 확인합니다. 프레임 수는 실행마다 달라질 수 있습니다.

로그마다 `FAIL`이 없고 검사 이름 뒤에 `verdict true`가 있어야 통과입니다. 앱이 종료돼도 판정이 없으면 통과로 세지 않습니다. macOS 15 이상에서 출력 경로 앞에 `--record`를 넣으면 이 앱의 창만 소리와 커서 없이 녹화합니다. 로그에 `finished`가 찍히고 지정한 경로에 `.mp4`가 붙은 파일이 생겼는지 확인하세요. `--quiet-scene`을 함께 쓰면 시험 창의 제목 표시줄과 설명을 숨길 수 있습니다.

창턱 검사는 처음 위치·방향·호기심·피로와 짧은 대기 시간을 맞춘 뒤 창 크기를 바꿉니다. 경로와 응답은 산책 코드가 정합니다. 친구 놀이는 둘이 제안에 응하는 상황을 만들고 두 손은 무작위로 고릅니다. 이 검사로 평소 산책에서 각 장면이 얼마나 자주 나오는지는 알 수 없습니다. 물리 마우스 입력이나 다른 앱으로의 클릭 전달, 실제 게임과 Windows 실행은 검사하지 않습니다.

`./test.sh`는 공용 엔진에서 다른 동작 중에 창턱·포인터·친구를 알아차린 뒤 최대 2초 안에 한 번만 판단하는지 검사합니다. 활동 단서 검사는 모의 창과 입력 시각을 씁니다. 지원하는 글쓰기·개발·그림·영상 편집 창에서 96포인트 이내에 포인터가 멈춘 뒤 입력이 이어질 때만 새 접근을 미룹니다. 브라우저와 미확인 앱, 진행 중인 놀이와 빠르게 스치는 포인터도 따로 비교합니다.

## 함께하기 확인

앞 절에서 만든 시험용 바이너리와 임시 출력 폴더를 사용합니다. 다음 명령은 샘플 두 명으로 우클릭 메뉴를 열고 찜 목록, 게임 정보, 코디, 직접 조작, 포커스 이탈과 창 가림을 검사합니다. 로그에 `FAIL`이 없고 `partner-panel verdict true`가 있어야 합니다.

```bash
"$qa" --qa 22 --partner-panel --count 2 "$out/partner" | tee "$out/partner.log"
grep 'partner-panel verdict true' "$out/partner.log"
```

일반 샘플은 실제 개인 장비가 없으므로 빈 찜 목록과 조회 불가 안내를 확인합니다. `--partner-wish`와 `--conversation-study`는 별도로 준비한 두 명의 오프라인 시험 자료가 필요합니다. 이 자료는 저장소나 배포 ZIP에 포함하지 않습니다. `--record`는 macOS 15 이상에서 실행 중인 시험 앱의 창만 무음으로 기록합니다. 일반 빌드에는 이 검사 경로가 없습니다.

일반 빌드에서는 `--sample --count 2`로 실행하고 보이는 캐릭터를 우클릭해 **함께하기 → 직접 조작 → 조작 시작**을 누르세요. 조작 창을 선택한 동안에만 방향키·`Space`·`X`에 반응하고, `Esc`를 누르거나 다른 창으로 바꾸면 조작이 끝나는지 확인하세요. **일·유튜브·휴식**에서는 바닥에서만 움직여야 합니다. [활동과 직접 조작 안내](README.md#직접-조작)를 참고하세요.

숙제 답변은 같은 캐릭터의 한국 시각 기준 오늘 기록 중 조회 후 10분 미만인 경우를 확인합니다. 게임 정보와 날짜별 코디는 가져온 시각부터 최대 30일이며, 더 이른 항목별 기한도 적용합니다. 샘플과 모의 시각 검사만으로 실제 계정 조회, 키체인 저장이나 실제 네트워크 응답을 확인할 수 없습니다.

## 그 밖의 시험용 빌드 검사

시험용 빌드는 별도 폴더에 만들 수 있습니다. 녹화는 macOS 15 이상에서만 사용하며 본인 프로세스의 창만 포함합니다. 화면에 시험용 풍경 창이 나타납니다. 소리와 커서는 기록하지 않습니다. QA에서는 입력이 끊겨도 산책이 계속되도록 무입력 시간을 0으로 주며, --profile은 중간에 61초 무입력에 해당하는 상태와 산책 중지도 시험합니다. --inspect 는 설정 화면과 인원 전환을 자동 시험하고 --drag 는 오버레이에 합성 NSEvent를 전달합니다. --life 는 샘플의 설정만 바꾸며 장면별 값을 화면에 표시합니다. 처음 30초에는 민트의 걷기를 끄고, 30초부터 두 명 모두 걷기를 높입니다. 64초부터 보라도 생활 행동을 켜고 두 명 모두 점프·등반을 높입니다. 파일 이름은 겹치지 않도록 새 경로를 사용하세요.

숙제 검사는 샘플만 사용합니다. `--home-check`는 창과 오버레이에 앱 내부 마우스·키 이벤트를 전달하고 보라 로봇의 마지막 일일 퀘스트만 모의 완료로 바꿉니다. `--home-edges`는 드래그와 중지·교체, 입력 통과 및 화면 경계를 점검합니다. `--home-layout`은 조회 중·실패 등 합성 자료를 실제 앱 크기로 표시합니다. `--home-switches`는 캐릭터 선택 버튼을 번갈아 48번 누릅니다. 로그에서 `HOME FAIL`이 없는지와 `home-verdict 1 true true true`를 확인합니다. --home-platform은 같은 위치에서 투명한 보조 창과 보이는 창에 번갈아 놓고, 메뉴를 연 채 발판이 사라지는 경우를 검사합니다. 녹화와 모의 완료 명령은 QA 빌드 전용입니다.

QA에서 `--qa 24 --six-check`는 합성 명단과 샘플로 여섯 명 선택, 산책, 모든 캐릭터의 공통 설정을 확인합니다.

- `--qa 24 --activity-menu`로 캐릭터 주변의 다섯 활동 이모지, 현재 선택의 노란 불빛, 메이플 하위 메뉴, 키보드, 숙제 전환을 확인합니다. 명령 뒤에는 결과 파일의 접두 경로를 지정합니다.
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

구석에 앉은 두 샘플의 위치와 발 모양, 얼굴이 탭과 졸기 전후에도 맞게 표시되는지 앱 내부 그림으로 대조합니다. 세 관계에서 표정을 여섯 번 번갈아 주고받는지 확인하고, 중간에 나온 짧은 응답은 지속 시간과 기본 표정 복귀를 따로 검사합니다. 종료 코드가 0이고 `rhythm FAIL` 없이 `rhythm verdict true`가 표시되어야 합니다.

QA에서 `--qa 20 --game-cover`는 오프라인 샘플 두 명과 앱 자체의 시험 창으로 게임 가림을 검사합니다. 샘플 그림을 메모리에 그려 보이는 부분과 클릭 가능한 부분을 대조하고, 창 뒤로 걷기와 왕복 드래그, 창 이동과 숨김, 등반 차단을 껐을 때의 동작을 확인합니다. 화면을 촬영하거나 게임을 실행하지 않습니다. `game-cover FAIL`이 없고 `game-cover verdict true`가 표시되어야 합니다.

`--qa 24 --window-cover`는 일반 창이 샘플을 덮은 뒤 캐릭터가 스스로 빠져나오고, 같은 창 앞을 다시 걷는지 확인합니다. 시험 창을 클릭해 앞으로 가져오는 상황과 창을 다른 캐릭터로 옮기는 상황도 검사합니다. `window-cover FAIL`이 없고 `window-cover verdict true`가 표시되어야 합니다.

`--qa 16 --cover-max`는 설정을 꺼도 최대화한 창과 게임 창이 펫을 계속 가리는지 확인합니다. 최대화하지 않은 일반 창에서 양옆으로 나갈 수 없을 때만 설정에 따라 가림이 달라져야 합니다. 창을 줄이거나 닫았을 때의 위치도 검사합니다. 시험용 설정은 파일에 저장되지 않습니다. `cover-max FAIL`이 없고 `cover-max verdict true`가 표시되어야 합니다.

`--qa 18 --cover-excluded`는 창 하나를 제외할 때와 앱 전체를 제외할 때를 비교합니다. 펫이 같은 창을 두 번 지나도 가려지고 클릭이 통과하는지, 제외를 풀면 그 자리에서 다시 보이는지 확인합니다. `cover-excluded FAIL`이 없고 `cover-excluded verdict true`가 표시되어야 합니다.

`--qa 14 --cover-ledge`는 샘플 한 명을 좁은 창 위에 놓고 다른 한 명은 바닥에 둡니다. 같은 앱의 다른 일반 창이 발판 뒤에 있을 때 두 창이 겹치거나 떨어져 있어도 발판 위 펫이 보이고 클릭되는지 확인합니다. 같은 장면에서 그리기 순서만 바꿔 앞 창에 가린 부분은 클릭이 통과하고 발판이 앞으로 돌아오면 바로 복구되는지 검사합니다. 별도 가상 좌표로 공중 이동과 등반, 게임과 현재 활동에 지정한 창, 직접 제외한 창과 최대화한 창의 가림도 확인합니다. `cover-ledge PASS` 24건과 `cover-ledge verdict true`가 표시되어야 합니다.

QA에서 `--qa 12 --check-rising`은 앱이 만든 투명 패널 하나의 위치만 읽고 25 ms 간격의 모의 시각으로 검사합니다. 250 ms와 400 ms 동안 올라오는 윗선에 한 샘플의 발만 붙는지, 패널이 바닥에 살짝 드러난 채 멎거나 중간 위치가 생략되면 두 샘플 모두 바닥을 계속 걷는지 확인합니다. 처음부터 다 열린 패널 뒤에서 몸이 가려지는지, 상승 중 패널을 닫으면 캐릭터가 떨어져 착지한 뒤 다시 걷는지, 빠른 조회가 멈추는지도 검사합니다. `rising PASS` 여섯 건과 `rising verdict true`를 확인하세요. 실제 Dock과 시작 메뉴를 열거나 화면을 촬영하지 않습니다.

QA에서 `--qa 19 --pull-down`은 오프라인 샘플 두 명 중 먼저 창을 오르는 캐릭터를 앱 내부 마우스 이벤트로 끌어내립니다. `pull held`, `pull landed`, `pull resumed`가 모두 `true`이고 `pull unexpected return`이 없어야 합니다. `./test.sh`에서 60·180·300·600초의 경계와 마지막 끌어내림 이후 600초의 기록 만료, 같은 앱의 여러 창, 소유자 변경과 수동 배치를 모의 시각으로 따로 검사합니다.

QA에서 `--qa 15 --tap-check`와 출력 경로를 지정하면 오프라인 샘플의 자동 클릭 반응을 세 번 검사합니다. 한 번 누른 뒤 반응이 이어지는 동안 AppKit 클릭 이벤트를 여섯 번 더 보냅니다. 캐릭터가 제자리에 머물고 반응이 다시 시작되지 않아야 합니다. 눈길만 주면 `faces []`가 나오고, 표정을 지으면 `faces [1]`, `faces [2]`, `faces [5]` 중 하나가 나옵니다. 표정은 반응보다 먼저 사라질 수 있습니다. 한 반응 안에서 표정이 바뀌거나 사라졌다 다시 나타나면 실패합니다. 다음 반응에서 같은 표정을 다시 짓는 것은 정상입니다. 로그에 `FAIL`이 없고 `tap released`가 세 번, 각각 `repeated 6`이 나와야 합니다. `--qa 27`로 늘리면 총 여섯 번 검사합니다. `--record`를 경로 앞에 추가하면 앱 창과 확대 화면을 녹화합니다.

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
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 110 --record --story --two --tempo "$PWD/evening"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 114 --record --story --two "$PWD/story-test"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 94 --record --life "$PWD/life-test"
"../qa-stage/메이플 파트너.app/Contents/MacOS/MapleAvatar" --qa 43 --profile "$PWD/metrics"
~~~

Checks/CoreTests는 기존 Windows 이동·만남 검사를 공용 행동 코드와 Mac 호환 계층에서 다시 실행합니다. 전체 WPF 검사나 실제 온라인 연동 결과와 구분합니다. .NET 런타임 고지와 라이선스는 앱 내부 Contents/Resources/Runtime에 있습니다.

공용 엔진의 `seated-expressions` 검사는 자발적으로 앉은 샘플을 누르는 순간부터 표정이 끝날 때까지 매 프레임 중심과 발 높이, 앉은 그림이 유지되는지 대조합니다. 우클릭, 숙제 완료, 인사, 그림 도착 지연과 무효화, 드래그와 낙하, 생활 행동 해제도 확인합니다. `seated-faces`는 앉은 그림의 중복과 오류, 재시도, 요청 취소를 검사합니다. 두 검사 모두 `./test.sh`에 포함됩니다.

## 업데이트 검증

### 0.24.0 정식판과 전환판 구분

정식판은 새 출력 폴더에서 `FLAGS` 없이 빌드하세요. `Info.plist`의 `CFBundleShortVersionString`은 `0.24.0`, `CFBundleVersion`은 `12400`입니다. 정식판에는 전환용 `MaplePartnerVersion` 키를 넣지 않습니다. `build.sh`가 설치 도구와 앱에 로컬 서명을 적용합니다.

기존 `v1.23.1`은 메이플 펫을 파트너 0.23.0으로 옮기는 전환판입니다. 이 번들의 `CFBundleShortVersionString`은 `1.23.1`, `MaplePartnerVersion`은 `0.23.0`입니다. 전환판과 `v0.23.0` 정식판 모두 제품 버전 0.23.0을 기준으로 다음 업데이트를 찾습니다. `transition.sh`는 0.23.0 전용이므로 0.24.0 빌드에서 실행하지 않습니다. 기존 두 태그와 자산을 유지하고 GitHub의 Latest 표시는 `v1.23.1`에 남겨 두세요.

### ZIP 검사

정식판 파일명은 `Maple-Partner-0.24.0-mac-arm64.zip`입니다. 압축 파일의 경로는 `Maple-Partner-0.24.0-mac-arm64/메이플 파트너.app/Contents/`로 시작해야 합니다. 일반 파일만 넣고 별도 디렉터리 항목·심볼릭 링크·`__MACOSX`는 제외하세요. 압축 파일 192 MiB, 압축 해제 후 512 MiB, 항목 2,048개가 상한입니다. 두 실행 파일의 실행 권한을 유지하세요.

아래 예시는 `Mac` 폴더에서 직접 만든 ZIP의 위치를 `zip`에 지정한 뒤 파일 목록·무결성·버전·권한·서명을 확인합니다. 목록에서 최상위 폴더와 각 항목의 종류도 확인하세요. 검사용으로 새 임시 폴더에 풉니다.

~~~bash
(
  set -eu
  zip="../stage/Maple-Partner-0.24.0-mac-arm64.zip"
  zipinfo -l "$zip"
  unzip -t "$zip"
  shasum -a 256 "$zip"
  unpacked="$(mktemp -d)"
  ditto -x -k "$zip" "$unpacked"
  app="$unpacked/Maple-Partner-0.24.0-mac-arm64/메이플 파트너.app"
  info="$app/Contents/Info.plist"
  test "$(plutil -extract CFBundleShortVersionString raw -o - "$info")" = 0.24.0
  test "$(plutil -extract CFBundleVersion raw -o - "$info")" = 12400
  if plutil -extract MaplePartnerVersion raw -o - "$info" >/dev/null 2>&1; then exit 1; fi
  test -x "$app/Contents/MacOS/MapleAvatar"
  test -x "$app/Contents/Helpers/MapleUpdate"
  codesign --verify --deep --strict "$app"
  echo "$app"
)
~~~

업데이트 도구는 공개된 정식판 `v0.24.0`의 자산에서 정확한 파일명·다운로드 URL·크기·`state=uploaded`·`digest=sha256:…`를 확인합니다. 로컬 해시와 GitHub에 표시된 해시를 대조하세요. 정상 빌드와 모의 ZIP 검사만으로 공개 자산을 내려받아 설치할 수 있는지까지 확인할 수는 없습니다.

### 공개 릴리스로 확인할 때

다음 시험용 명령은 GitHub의 공개 버전 정보만 확인합니다. 창을 숨기기 전과 다시 연 뒤의 화면을 각각 저장합니다. 0.24.0 알림을 보려면 `oldQA`에 제품 버전 0.23.0인 시험용 사본의 `Contents/MacOS/MapleAvatar` 경로를 지정하세요. 같은 버전에는 새 버전 알림이 뜨지 않습니다.

~~~bash
"${oldQA:?0.23.0 시험용 사본의 Contents/MacOS/MapleAvatar 경로를 지정하세요}" --qa 12 --badge-check "$PWD/notice"
~~~

**아래 명령은 실제로 앱을 교체합니다.** `oldQA`에는 쓰기 가능한 별도 폴더에 둔 0.23.0 시험용 앱 사본의 실행 파일 경로를 지정하세요. **업데이트** 버튼과 같은 동작으로 새 정식판을 내려받아 설치한 뒤 재시작합니다. 개인 계정은 사용하지 않습니다. 샘플 두 명으로 재시작한 앱에서 제품 버전을 확인하세요. 이 검사는 평소 시작 시의 자동 설치 여부까지 판정하지 않습니다. 자동 설치는 **설정 → 앱 전체 → 자동 업데이트**를 켠 뒤 다음 일반 실행에서 확인합니다.

~~~bash
"${oldQA:?0.23.0 시험용 사본의 Contents/MacOS/MapleAvatar 경로를 지정하세요}" --qa 25 --update-check "$PWD/release"
~~~

[버전과 배포 ZIP 규칙](../UPDATES.md)

## 행동 비교

맥 앱의 실제 PetCore와 내장 런타임을 읽는 비교 검사입니다. Apple Silicon용 Python 3로 실행하세요. 신뢰하는 로컬 빌드에서만 실행하세요. 앱 두 개를 비교하려면 각 경로로 독립된 프로세스를 한 번씩 시작하세요. 앱은 샘플 모드로 초기화하고 설정을 디스크에 저장하지 않습니다. 각 실행의 무작위 선택은 달라집니다.

~~~bash
/opt/homebrew/bin/python3 -B Checks/Compare.py "../stage/메이플 파트너.app" > run.jsonl
/opt/homebrew/bin/python3 -B Checks/Compare.py "../stage/메이플 파트너.app" --mirror > placement.jsonl
~~~

비교기는 초당 40회 시간을 갱신합니다. video는 설정 창에서 호수 창으로 5초 후 변경, open은 고정 창 하나, pair는 높이가 다른 두 창, empty는 창 없음, changing은 20초마다 다른 배치입니다. --mirror는 앞뒤 순서를 바꾸는 조건을 포함합니다. --two를 QA 녹화 명령의 --record 다음에 넣으면 높이가 다른 실제 창 두 개를 띄웁니다. QA의 event는 시간, 캐릭터 번호, 이동 상태·행동·앉기 표시·인사·몸짓 그림·줄 종류·발판 번호 순서입니다.
