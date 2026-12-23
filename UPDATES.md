# 메이플 펫의 앱 내 업데이트

1.20.0부터 왼쪽 아래 **업데이트**로 설치합니다. 버튼이 없는 이전 버전은 한 번 직접 교체해야 합니다. 별도 상주 서비스와 자동 조회는 없습니다. 네트워크 요청은 공개 릴리스 정보와 사용자 플랫폼에 맞는 ZIP에 한정합니다. 계정 키와 설정을 보내지 않습니다.

## 다음 버전을 배포할 때

- Mac Info.plist의 표시 버전과 Windows 프로젝트의 Version을 같은 세 자리 형식으로 올립니다. Mac 빌드 번호도 올립니다. 임시 빌드에 실제 정식 버전보다 높은 번호를 지정하면 그보다 높은 버전이 공개될 때까지 업데이트되지 않습니다.
- 태그는 vX.Y.Z로 지정하고 GitHub 최신 정식 릴리스로 공개합니다. 먼저 초안에 두 ZIP을 올리고 각 파일의 크기와 SHA-256을 확인하세요. 두 플랫폼의 버전이 태그와 일치해야 합니다.
- Mac은 서명한 앱 전체를 넣습니다. ZIP에 실행 권한을 보존하며 개별 파일 항목만 저장합니다. 별도 디렉터리 항목과 심볼릭 링크를 넣지 않습니다. 경로는 다음과 같습니다.

~~~text
Maple-Pet-X.Y.Z-mac-arm64.zip
  Maple-Pet-X.Y.Z-mac-arm64/메이플 펫.app/Contents/Helpers/MapleUpdate
  Maple-Pet-X.Y.Z-mac-arm64/메이플 펫.app/Contents/MacOS/MapleAvatar
  Maple-Pet-X.Y.Z-mac-arm64/메이플 펫.app/Contents/Info.plist
  Maple-Pet-X.Y.Z-mac-arm64/메이플 펫.app/Contents/Resources/…
  Maple-Pet-X.Y.Z-mac-arm64/메이플 펫.app/Contents/_CodeSignature/…
Maple-Pet-X.Y.Z-win-x64.zip
  Maple-Pet-X.Y.Z-win-x64/메이플 펫.exe
~~~

- Windows는 제품명이 메이플 펫인 win-x64 단일 EXE를 사용합니다. 버전과 제품명은 파일의 버전 리소스에서 읽습니다. ZIP에 동봉한 문서와 체크섬은 설치 대상에서 제외됩니다.
- 다운로드 한도는 192 MiB, 압축 해제 한도는 512 MiB, ZIP 항목은 최대 2,048개입니다. 릴리스 파일은 기존과 같은 위치와 구조를 유지해야 합니다.

## 확인과 복구

[최신 정식 릴리스 API](https://docs.github.com/en/rest/releases/releases#get-the-latest-release)와 [릴리스 파일 정보](https://docs.github.com/en/rest/releases/assets#get-a-release-asset)를 사용합니다. 고정한 저장소의 HTTPS 주소, 정확한 파일명, 크기 및 GitHub가 반환한 SHA-256이 모두 일치해야 합니다. 이 검사는 GitHub와 저장소의 배포 권한을 신뢰합니다. 별도 배포자 서명을 검증하는 방식은 아닙니다.

앱 옆의 임시 폴더에 파일을 준비합니다. Mac은 번들 ID, 버전과 코드 서명을 검사한 뒤 기존 앱과 새 앱의 위치를 한 번에 교환합니다. Windows는 실행 파일의 복사본이 기존 프로세스 종료를 기다렸다가 백업을 남기고 EXE를 교체합니다. 새 앱의 초기화가 확인되면 이전 Mac 앱을 휴지통으로 옮기고 Windows 백업 파일을 정리합니다.

새 버전이 실행되지 않거나 준비 신호 전에 종료하면 이전 버전으로 복구를 시도합니다. 시스템 승인 대기 등으로 프로세스가 살아 있고 응답이 늦으면 두 사본을 보존합니다. 이 경우 두 앱을 모두 종료하고 앱 옆의 숨은 폴더 이름이 .maple-pet- 으로 시작하는지 확인하세요. Mac은 그 안의 메이플 펫.app, Windows는 previous.exe가 백업입니다. 버전을 확인한 뒤 원래 위치에 복원하세요. 사용자 설정과 키 저장소는 이 폴더에 없습니다.
