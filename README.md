# SteadyWindow

3D 게임이나 1인칭 영상을 볼 때 생기는 멀미를 줄여 주는 Windows 오버레이입니다.
오버레이는 **OBS·Discord 화면 공유·캡처 도구에 찍히지 않습니다** (`SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)`, Windows 10 2004 이상).

## 기능
| 기능 | 하는 일 |
|---|---|
| 고정 기준점 | 화면 중앙에 움직이지 않는 점·십자선·원을 띄웁니다 (모양·색·크기·위치 조절) |
| 정적 비네트 | 화면 가장자리를 항상 살짝 어둡게 해서 주변 시야의 움직임 자극을 줄입니다 |
| 동적 비네트 | 화면이 빠르게 움직일 때만 가장자리를 어둡게 합니다 (VR 터널링 방식, Desktop Duplication으로 감지) |
| 고정 프레임 | 화면 가장자리에 움직이지 않는 창틀을 둘러 기준을 만듭니다 |
| 휴식 알림·멀미 기록 | 오버레이가 켜진 시간을 세서 휴식을 알리고, 0~10 멀미 점수를 기록해 플레이 간격을 자동으로 조정합니다 |
| 게임별 프로필 | 맨 앞 프로세스를 감지해 게임마다 다른 설정을 적용하고, 자동 모드에서는 등록한 게임에서만 표시합니다 |

## 설치
[Releases](https://github.com/Hoone02/SteadyWindow/releases/latest)에서 `SteadyWindow-win-Setup.exe`를 받아 실행하세요. 관리자 권한도 .NET 설치도 필요 없습니다.
설치 위치는 `%LocalAppData%\SteadyWindow`이고, 시작 메뉴와 바탕화면에 바로가기가 생깁니다. 제거는 Windows 설정 → 앱에서 할 수 있습니다.
설치 없이 쓰려면 `SteadyWindow-win-Portable.zip`을 받으세요.

### 자동 업데이트
켤 때마다 GitHub 최신 릴리즈를 확인합니다. 새 버전이 있으면 뒤에서 받아 설치한 뒤 자동으로 다시 켜집니다.
설정 → 일반 → **자동 업데이트**에서 끌 수 있고, **지금 확인**으로 바로 확인할 수도 있습니다.

## 개발
```
dotnet run --project src/SteadyWindow
```
트레이 아이콘을 더블클릭하면 설정이 열립니다. 직접 빌드해 실행한 exe에서는 자동 업데이트가 동작하지 않습니다.

### 릴리즈 내기
```
git tag v0.2.0
git push origin v0.2.0
```
태그를 올리면 GitHub Actions(`.github/workflows/release.yml`)가 다음을 차례로 합니다.
1. 테스트
2. self-contained 빌드
3. [Velopack](https://velopack.io)으로 설치기와 업데이트 패키지 생성 (이전 버전과의 차이만 담은 델타 업데이트 포함)
4. 릴리즈 게시

버전 번호는 태그에서 가져옵니다.

## 단축키
- `Ctrl+Alt+S` 전체 켜기/끄기 · `Ctrl+Alt+C` 기준점 · `Ctrl+Alt+V` 비네트 · `Ctrl+Alt+F` 프레임
- `Ctrl+Alt+L` 십자 기준선 · `Ctrl+Alt+E` 가장자리 표시 · `Ctrl+Alt+D` 점 타일
- `Ctrl+Alt+↑/↓` 동적 비네트 강도 · `Ctrl+Alt+B` 멀미 기록

## 주의
- 게임이 **독점 전체화면**이면 오버레이가 그 위에 그려지지 않습니다. **테두리 없는 창 모드**를 쓰세요 (감지하면 알려 줍니다).
- 설정과 기록은 `%APPDATA%\SteadyWindow`에 저장됩니다.

## 테스트
```
dotnet test
```
`MotionDetectorIntegrationTests`는 실제 화면을 캡처하므로 로그인한 데스크톱 세션에서만 통과합니다.
