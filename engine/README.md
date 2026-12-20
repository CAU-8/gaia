# engine/ — Godot 4.7.2 .NET 3D 뷰어 프로젝트

This folder is the Godot 4.7.2 .NET (C#) project for Gaia. It can generate a planet inside the engine with the `Gaia` C# library (`src/Gaia`), bake the corridor and globe files into `user://runs/`, and show them: the corridor heightmap, the surrounding 25 m terrain, water surfaces, the water table, cave meshes, a strata cross-section, and the whole planet as a globe. The player can fly through everything (noclip) or walk (including entering caves). Axes: X = east, Y = up, Z = south, in metres, in a local frame around a corridor reference point. Smoke tests run with `uv run pytest -m godot tests/test_engine.py`.

> 수치 배열 지도만으로는 "이 골짜기를 실제로 걸어가면 절벽과 강, 동굴이 어떻게 느껴지는가"를 확인하기 어렵습니다. 이 폴더는 생성된 땅을 직접 걷고 날아다니며 단면을 잘라 보는 **Godot 4.7.2 .NET** 프로젝트입니다. 시작 화면에서 곧바로 생성기(`src/Gaia`)를 호출해 행성 → 히어로 유역 → 회랑(6 km × 1 km 3D 보행 구역) → 지구본을 만들 수 있고, 노이즈 비교본(`gaia noise`)이나 CLI·스튜디오가 미리 구워 둔 폴더도 그대로 열 수 있습니다. C# 스크립트를 사용하므로 반드시 **Godot .NET 버전(`mono`)**으로 열어야 합니다.

---

## 직접 돌려 보기

### 1. Godot .NET 버전 준비 (처음 한 번)

```bash
./scripts/setup.sh --godot          # Windows: powershell -ExecutionPolicy Bypass -File scripts\setup.ps1 -Godot
```

설치 스크립트가 Godot 4.7.2 .NET 버전을 `.tools/godot-net/`에 내려받고 SHA-512 해시를 검증합니다(.NET 10 SDK도 설치되어 있어야 함). 아래 예시 명령은 저장소 루트에서 실행 파일 경로를 `GODOT` 변수에 담아 둔 기준입니다.

| 운영체제 | `GODOT` 경로 |
|---|---|
| macOS | `.tools/godot-net/Godot_mono.app/Contents/MacOS/Godot` |
| Linux (x86_64) | `.tools/godot-net/Godot_v4.7.2-stable_mono_linux_x86_64/Godot_v4.7.2-stable_mono_linux.x86_64` |
| Windows (x64) | `.tools\godot-net\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe` |

다른 위치에 설치한 Godot .NET 실행 파일은 환경 변수 `GODOT_NET`으로 지정할 수 있습니다.

### 2. 엔진 시작 화면에서 바로 행성 만들기

```bash
$GODOT --path engine -e     # Godot 편집기로 열기
```

1. 편집기에서 프로젝트 실행(`F5`, macOS는 `Cmd+B`)을 누르면 C# 어셈블리를 빌드하고 시작 화면(`start.tscn`)이 열립니다.
2. 행성(`earth`, `mars`, `small10`), 프로필(`tiny`), 만드는 방법(`Gaia` 또는 `노이즈 비교본`)을 고르고 생성 버튼을 누릅니다.
3. 진행 막대가 100%까지 차면 회랑 장면이 열립니다(`tiny` 기준 순수 생성 시간은 MacBook Air M3에서 약 1.2초이며, 첫 실행 시 C# 빌드와 장면 로딩 시간이 더해집니다).

### 3. 명령줄에서 구운 회랑 바로 열기

```bash
uv run gaia all --profile tiny
dotnet build engine/Gaia.Engine.csproj
$GODOT --path engine -- --baked-dir="$(pwd)/out/earth/corridor"
```

- `--baked-dir`에 회랑 폴더(`corridor/`)의 절대 경로를 주면 첫 진입 시 시작 화면을 건너뛰고 곧바로 회랑 장면이 열립니다(`N` 키를 누르면 시작 화면으로 이동).
- 원하는 위도·경도에 히어로 유역을 지정하거나, 이미 만든 행성에서 유역 위치만 바꿔 다시 구울 수도 있습니다.

```bash
# 처음부터 특정 위경도에 히어로 배치 (유효하지 않은 좌표면 가장 가까운 후보 안내)
uv run gaia all --profile tiny --set 'hero.site_lat_lon_deg=[8.39, -0.92]'

# 기존 행성은 그대로 두고 히어로 위치만 옮겨 재베이킹
uv run gaia hero --from out/earth --set 'hero.site_lat_lon_deg=[8.39, -0.92]'
uv run gaia bake --hero out/earth/hero
```

| 기타 실행 방법 | 명령 |
|---|---|
| 노이즈 비교본 열기 | `uv run gaia noise --profile tiny --seed 0` 실행 후 `$GODOT --path engine -- --baked-dir="$(pwd)/out/earth-noise/corridor"` ([docs/noise_world.md](../docs/noise_world.md)) |
| 편집기 없이 시작 화면 바로 띄우기 | `dotnet build engine/Gaia.Engine.csproj` 후 `$GODOT --path engine` |
| 창 없이 헤드리스 생성 (자동화·테스트용) | `HOME=$(mktemp -d) $GODOT --headless --path engine -- --generate --profile=tiny --seed=0 --quit-when-done` (`--noise` 추가 시 노이즈 비교본 생성, 완료 시 `GAIA_GENERATE_OK <폴더>` 출력) |
| 새 리소스·스크립트 임포트 갱신 | `HOME=$(mktemp -d) $GODOT --headless --path engine --import` |

**중요:** `--headless` 및 `--import`를 터미널에서 실행할 때는 반드시 `HOME=$(mktemp -d)`(Linux는 `XDG_CONFIG_HOME`·`XDG_DATA_HOME`, Windows는 `APPDATA`·`LOCALAPPDATA` 포함)로 임시 사용자 폴더를 지정해야 로컬 Godot 편집기 설정이 덮어써지지 않습니다([docs/history.md](../docs/history.md) 2026-10-02 기록).

---

## 회랑 장면 조작키

초기 모드는 지형과 벽을 통과해 자유롭게 이동하는 비행(노클립) 모드입니다. 왼쪽 아래 도움말은 `H` 키로 숨길 수 있습니다.

| 키 / 입력 | 기능 |
|---|---|
| `V` | **비행 ↔ 보행 전환.** 비행은 지형과 동굴 벽을 통과하고, 보행은 지형·동굴 충돌면 위를 걸으며 입구와 싱크홀로 들어갑니다(암반 내부에서 보행으로 전환하면 지표면으로 올라오고, 동굴 공간 내부라면 해당 통로 바닥에 착지) |
| `W` `A` `S` `D` | 이동 (비행 시 시선 방향, 보행 시 수평 이동) |
| `Space` · `E` / `Q` · `Ctrl` | 상승 / 하강 (보행 모드에서 `Space`는 점프) |
| `Shift`, 마우스 휠 / 트랙패드 스크롤 | 5배 가속 비행, 비행 기본 속력 1.25배 단위 조절 (`1 ~ 3,000 m/s`) |
| 화면 클릭 / `Esc` | 마우스 시점 회전 잠금 / 마우스 커서 해제 (우측 패널 버튼을 클릭할 때) |
| `1` ~ `8` / `Shift + 1 ~ 6` / `0` | 개별 레이어 켜기·끄기 / 해당 레이어 단독 보기(Solo) / 기본 레이어 전체 보기 |
| `X` / `[` · `]` | **단면 칼** 켜기·끄기(카메라 앞 15 m 수직 평면으로 지형·물·동굴을 잘라 땅속 지층 표시) 및 단면 거리 당기기·밀기 (`10 m/s`, `Shift` 시 `50 m/s`) |
| `T` / `Shift + T` | 다음 / 이전 동굴 입구 앞으로 이동 (보행 모드에서는 입구 바로 앞 지면에 서서 곧장 `W`로 걸어 진입 가능) |
| `G` | 지표 색상 전환: 자연색(토양·충적층·노출 암반) ↔ 지질도(토양 아래 10 m 이내 첫 기반암 색상) |
| `F` | 손전등 켜기·끄기 (어두운 동굴 내부 탐색용) |
| `M` / `N` | 3D 지구본 장면([GLOBE.md](GLOBE.md))으로 전환 / 시작 화면(새 행성 생성·지난 실행 목록)으로 이동 |
| `Tab` / `H` / `P` | 우측 레이어 패널 숨기기 / 좌하단 조작 도움말 숨기기 / 좌상단 프레임 속도(FPS)·삼각형 수 표시 숨기기 |
| `-` / `=` | UI 글자·패널 배율 10% 단위 축소·확대 (`60 ~ 250%`, 설정 자동 저장) |

---

## 회랑 8개 레이어

| 번호 | 레이어 이름 | 원본 파일 | 화면 표현 |
|---|---|---|---|
| `1` | 회랑 지형 (걷는 땅) | `heightmap` | 보행 구역 높이맵(`laptop` 2 m, `tiny` 8 m 간격). 자연색 모드에서는 최상층 재질(토양=초록, 충적층=모래색, 맨 암반=암석 고유색)로 렌더링 |
| `2` | 주변 지형 (유역 전체) | `surround25` | 히어로 유역 전체 높이맵(`laptop` 25 m, `tiny` 100 m). 회랑 사각형 내부는 비워 2 m 지형이 드러나게 하고 가장자리에는 30 m 스커트 벽을 내려 이음매를 차폐 |
| `3` | 호수·강 수면 | `water` | 반투명 수면 메시 |
| `4` | 지하수면 | `water_table` | 상부 지하수면 높이를 나타내는 반투명 하늘색 면 (최초 활성화 시 생성) |
| `5` | 동굴 메시 | `caves.glb` | 동굴 내벽 3D 메시. 법선이 동굴 안쪽을 향하므로 바깥(단면 뷰)에서는 내부 통로가 투시되며, 보행용 충돌면이 함께 생성됨 |
| `6` | 지층 단면 | `strata.u8`, `strata_top`, `water_table_lower` | 단면 칼(`X`) 평면에 그려지는 지하 암석 분포(두꺼운 층 내부에는 15 m 주기 보기용 층리 명암 표시). 하부 지하수면 아래는 포화대 푸른 색조로, 상·하부 두 지하수면은 하늘색 실선으로, 10 m·50 m 깊이 눈금과 함께 표시 |
| `7` | 동굴 입구 구멍 | `cave_mouth` | 동굴 빈 공간이 지표와 만나는 구멍을 뚫어 시각적 입구와 보행 충돌 구멍을 동시에 개방(끄면 입구가 막힘) |
| `8` | 프랙탈 디테일 | `heightmap_detail`, `cave_mouth_detail` | 25 m 유역 격자가 담지 못하는 50 m 미만의 미세 지형 거칠기를 보강한 시각용 높이맵(솔버·점수표 수치와는 무관하며 `detail.fractal_gain`으로 강도 조절) |

---

## 동굴 보행 충돌 구조와 성능 최적화

### 1. 동굴 내부 걸어 들어가기 (`Scripts/CaveCollision.cs`, `HeightmapLoader.cs`)

- **청크 단위 동굴 충돌면:** `caves.glb` 삼각형을 수평 `128 m × 128 m` 조각으로 분할해 `ConcavePolygonShape3D`를 부착하므로 물리 엔진(Jolt)이 플레이어 주변 조각만 빠르게 판정합니다. 내벽 앞면만 막도록 설정되어 동굴 안에서는 바닥·벽을 밟고 걸으며 암반 밖에서는 막히지 않습니다.
- **정밀 입구 구멍 절단 (`BuildHoleSet`):** `HeightMapShape3D`에서 `cave_mouth < 0` 표본을 `NaN`으로 비우면 인접 1칸까지 넓게 구멍이 뚫리므로, 경계 삼각형을 `cave_mouth = 0` 등치선으로 정밀 절단해 동굴 바깥쪽 땅은 양면 덧판 폴리곤으로 메우고 안쪽 구멍만 마개(7번 레이어 토글용)로 분리합니다.
- **가장자리 보호벽과 낙하 복귀:** 회랑 경계에서 잘린 동굴 통로 끝에는 보이지 않는 단방향 벽(`BuildEdgeWall`)을 세워 공허로 추락하는 일을 막고, 최저 지형·동굴 바닥보다 100 m 더 아래로 떨어지면 시작 위치로 복귀시킵니다(`Main.FallMarginM`). 또한 동굴 내부에서 `V` 키로 비행↔보행을 전환할 때는 레이캐스트로 동굴 내부 여부를 판별(`CaveCollision.Inside`)해 지표로 튕겨 올라가지 않고 통로 바닥에 자연스럽게 착지합니다.
- **보행 제약:** 캐릭터 등반 한계각(45°)보다 가파른 통로 경사나 지름 1 m 안팎의 좁은 구멍(플레이어 반지름 0.4 m)은 걸어 통과할 수 없으며, `tiny` 프로필(8 m 간격) 회랑에서는 반지름 2 m 통로가 해상도 한계로 열리지 않으므로 동굴 보행은 `laptop` 프로필이나 `--set profile.corridor.voxel_m=2.0`에서 확인합니다.

### 2. 비동기 분할 로딩과 64×64 청크 LOD 렌더링

- **백그라운드 로딩 (`CorridorFiles.cs`):** 약 108 MB 규모인 `laptop` 회랑 파일을 백그라운드 스레드에서 읽고 정점·충돌 배열을 준비한 뒤, 메인 스레드에서는 프레임당 25 ms 예산 안에서 청크와 Jolt 정사각 충돌 타일(최대 `257 × 257` 표본)을 조금씩 노드에 부착합니다. 덕분에 화면 멈춤 없이 진행 막대가 부드럽게 차오르며, `laptop` 시드 0 진입 시간이 기존 단일 프레임 25.0초에서 **약 1.5~3.8초**(헤드리스 스모크 기준 중앙값 0.93초)로 단축되었습니다. 누락·손상된 파일이 있어도 크래시 대신 '불러오기 문제' 대화상자에 원인과 재베이킹 명령을 안내하고 나머지 레이어로 장면을 엽니다.
- **64×64 지형 청크 + 화면 오차 1 px 기준 LOD (`HeightmapLoader.BuildChunkArrays`):** 300만 삼각형의 회랑과 327만 삼각형의 주변 지형을 `64 × 64`칸 청크로 쪼개 화면·그림자 범위 밖 청크를 컬링하고, 각 청크에 `2·4·8·16·32`칸 간격의 다단계 LOD 인덱스 버퍼를 두어 실제 고도와의 오차가 화면 1 px 미만인 거리부터 단순화 메시로 그립니다(청크 테두리 정점은 모두 유지해 경계 균열 방지, 표면 재질 색상은 텍스처 고도 `surface_y`로 참조해 색상 왜곡 방지).
- **실측 프레임 속도 (`laptop` 시드 0, MacBook Air M3, 1920 × 1080):** 단일 메시 시절 41~57 fps(그림자 삼각형 2,520만 개)에서 청크 LOD 적용 후 **시작 시점 79 fps(9.3 ms), 회랑 종단 시점 86 fps(9.4 ms), 상공 조감 100 fps(8.0 ms)**로 향상되었습니다.
- **고해상도·프로젝터 자동 UI 스케일링 (`UiScale.cs`):** 레티나 디스플레이 배율과 창 해상도 배율 중 큰 값을 기준으로 HUD 글자와 패널 크기만 선명하게 확대합니다(`-`/`=` 키로 수동 조절 가능).

---

## 막혔을 때

| 증상·오류 메시지 | 원인 | 해결 방법 |
|---|---|---|
| 편집기가 C# 스크립트를 로드하지 못함 | C# 미지원 표준 Godot로 프로젝트를 엶 | `.tools/godot-net/`의 **.NET 버전(`mono`)**으로 엽니다 |
| 회랑 중앙에 '불러오기 문제' 상자가 표시됨 | 회랑 폴더 경로가 비어 있거나 일부 파일이 누락·손상됨 | 상자에 표시된 재베이킹 명령을 실행하거나 `--baked-dir`에 `corridor/` 절대 경로를 지정합니다 |
| 지구본 화면에 '지구본 자료가 없습니다' 표시 | `globe/` 폴더가 생성되지 않음 (`--no-globe` 또는 평면 히어로 실행) | `uv run gaia all` 또는 시작 화면에서 행성 전체를 생성합니다 |
| 보행 모드에서 동굴 입구가 투명한 바닥에 막힘 | `7`번(동굴 입구 구멍) 레이어가 꺼져 있음 | `7` 키를 눌러 입구 구멍(시각 + 충돌)을 켭니다 |
| 새 C# 스크립트 추가 후 씬 참조가 깨짐 | `.uid` 메타데이터 파일 미생성 | 임시 `HOME`으로 `--headless --path engine --import`를 한 번 실행해 생성된 `.uid`를 함께 커밋합니다 |

---

## 자동화 스모크 테스트와 성능 측정

```bash
uv run pytest -m godot tests/test_engine.py
```

`tests/test_engine.py`는 C# 빌드 → 리소스 임포트 → 헤드리스 행성·노이즈 비교본 생성 → 회랑 스모크 테스트(`Tests/smoke.tscn`) 및 지구본 스모크 테스트(`Tests/globe_smoke.tscn`)를 격리된 임시 `HOME`에서 차례로 실행하고 CLI 산출물과의 파일 일치성, 청크 LOD 무결성, 충돌 타일 경계 보행, 동굴 진입·낙하 물리까지 검증합니다.

수동으로 개별 테스트·벤치마크 장면을 실행할 때도 반드시 임시 `HOME`을 사용합니다.

```bash
cd engine && dotnet build Gaia.Engine.csproj
H=$(mktemp -d)
HOME=$H $GODOT --headless --path . --import
HOME=$H $GODOT --headless --path . res://Tests/smoke.tscn -- --baked-dir=/절대경로/corridor --expect-baked
HOME=$H $GODOT --headless --path . res://Tests/globe_smoke.tscn -- --baked-dir=/절대경로/corridor --expect-globe
HOME=$H $GODOT --headless --path . res://Tests/load_timing.tscn -- --baked-dir=/절대경로/corridor
HOME=$H $GODOT --path . --disable-vsync --resolution 1920x1080 res://Tests/perf.tscn -- --baked-dir=/절대경로/corridor
```

---

## 엔진 데이터 형식 요약 및 폴더 구성

- **좌표계:** 회랑 기준점을 원점으로 삼는 오른손 지역 직교 좌표계(`X = 동`, `Y = 위`, `Z = 남`, 단위 `m`, 카메라 정면 `-Z = 북`)를 사용하여 단정밀도(`float32`)에서도 밀리미터 단위 위치 정밀도를 확보합니다.
- **높이맵 (`.bin` + `.json`):** 헤더 없는 리틀 엔디언 `float32` 행 우선 배열(`width × height × 4`바이트, 0번 행이 북쪽 끝)과 격자 간격·원점·최소/최대 고도를 적은 메타데이터 JSON 쌍입니다(`Heightmap.cs` 작성 → `HeightmapLoader.LoadStem` 로드).
- **지층 볼륨 (`strata.u8` + `strata.json` + `strata_top`) 및 동굴 (`caves.glb`, `entrances.json`):** `4 × 4 × 2 m` 복셀 암석 ID(0~11 암석, 17~26 층리 어두운 띠, 254 물, 255 공기)를 `R8` 3D 텍스처로 올려 단면 셰이더에서 렌더링하며, `caves.glb`는 에디터 임포트 캐시를 거치지 않고 런타임에 `GltfDocument.AppendFromFile()`로 직접 비동기 로드합니다.
- **macOS 데모 앱 내보내기 (`export_presets.cfg`):** Apple Silicon(`arm64`)용 `export/Gaia.app` 프리셋이 구성되어 있습니다(실제 내보내기 시 1.2 GB 크기의 Godot 4.7.2 `.mono` export templates 설치 필요).
- **Git 커밋 대상:** `project.godot`, `*.tscn`, `*.cs`, `*.gdshader`, `Gaia.Engine.csproj`·`.sln`·`packages.lock.json`, 그리고 `*.uid`·`*.import`는 커밋하며, `.godot/`, `baked/`, `export/`, `*.pck`는 제외합니다.
