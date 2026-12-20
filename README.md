# Gaia

Gaia is a procedural generator for an Earth-sized planet, written in C# (.NET 10). It solves plate-driven uplift, rainfall, and river incision as a steady state on a cube-sphere, then derives the subsurface (strata, groundwater, karst caves) from the same rock and water. One river basin is refined at 25 m and baked into a walkable 3D corridor for Godot 4.7.2 .NET, which can also generate planets directly. A scorecard checks physical invariants, Studio compares generated worlds side-by-side against seven real Earth datasets (ETOPO, CHELSA, Global Aridity, RiverATLAS, OCTOPUS, GLO-90, AfriSAR) with the same formulas, and a noise-only world generator (`gaia noise`) provides a full-planet baseline in Godot. This is a capstone project at Chung-Ang University (Fall 2026). Documentation is in Korean.

> 게임 속 지형은 흔히 노이즈(무작위 값을 매끈하게 겹쳐 만든 높이 무늬)만으로 만듭니다. 빠르고 보기에는 그럴듯하지만, 강이 바다까지 이어지지 않고 절벽이나 동굴이 왜 그 자리에 있는지 물리적으로 설명할 수 없습니다.
>
> Gaia는 지각판의 움직임부터 계산해 지구 크기의 행성을 통째로 만듭니다. 판이 부딪힌 곳에서 땅이 솟아오르고, 그 위에 내린 비가 강이 되어 산을 깎습니다. 산을 이룬 암석과 물의 흐름에서 땅속 지층과 지하수면, 동굴 높이가 함께 정해집니다. 만든 행성은 점수표로 물리 규칙 준수 여부를 검증하고, 스튜디오의 **진짜 지구와 비교** 탭에서 실제 지구 데이터 7종과 동일한 계산식으로 비교하며, 같은 시드의 노이즈 대조 행성(`gaia noise`)과 Godot 3D 화면에서 나란히 대조할 수 있습니다.

새로 합류했다면 이 문서 → [용어집](docs/glossary.md) → [한 장 요약](docs/brief.md) 순서로 읽는 것을 권합니다. 문서나 화면 문구를 작성할 때는 [Humanize.md](Humanize.md)와 [CLAUDE.md](CLAUDE.md)를 따릅니다.

---

## 직접 돌려 보기

### 1. 설치

macOS · Linux:

```bash
./scripts/setup.sh
```

Windows (PowerShell):

```powershell
powershell -ExecutionPolicy Bypass -File scripts\setup.ps1
```

설치 스크립트는 다음 세 가지를 처리합니다.

- **Python 3.13 및 기본 패키지 설치:** 파이썬 패키지 관리 도구인 `uv`가 없으면 GitHub 릴리스에서 압축 파일을 내려받아 스크립트에 고정된 SHA-256 해시를 검증한 뒤 설치합니다. 이어서 Python 3.13과 기본 의존성(웹 브라우저 기반 탐색 도구인 스튜디오 및 테스트 실행용 패키지)을 설치합니다.
- **.NET 10 SDK 확인:** 생성기 본체와 Godot 뷰어가 C#(.NET 10)으로 작성되어 있으므로 SDK가 필수입니다. 스크립트는 SDK를 직접 설치하지 않고, 없을 경우 운영체제별 설치 명령(macOS `brew install --cask dotnet-sdk`, Windows `winget install --id Microsoft.DotNet.SDK.10 -e`)을 안내합니다.
- **환경 점검 실행:** 설치가 끝나면 아래 2단계 점검 스크립트를 자동으로 실행합니다.

필요한 작업에 따라 아래 선택 옵션을 덧붙일 수 있습니다(Windows에서는 `-Godot`처럼 표기).

| 옵션 | 하는 일 |
|---|---|
| `--godot` | 오픈소스 3D 게임 엔진인 Godot 4.7.2 .NET 버전을 `.tools/godot-net/`에 내려받습니다. 엔진 뷰어를 실행하거나 테스트할 때 필요합니다 |
| `--data` | 실제 지구 원자료(약 4.5 GB)를 `data/pilot/`에 내려받습니다. 지구 기준 파일(`configs/reference/earth.json`)을 다시 생성하거나 매개변수 보정 연구를 할 때만 필요하며, 중단되어도 이어받기가 됩니다 |
| `--analysis` | 수문·지형 분석용 패키지(`pyflwdir`, `landlab`, MIT 라이선스)와 `analysis/` 연구 스크립트에 필요한 `numba`, `h5py`를 추가로 설치합니다. Intel Mac에서는 지원되지 않습니다 |
| `--gpl` | 비교 연구용 지형 시뮬레이션·분석 패키지(`fastscapelib`, `topotoolbox`, GPL 라이선스)를 설치합니다. 라이선스 격리를 위해 생성기에서는 호출하지 않으며 `analysis/`에서만 사용할 수 있습니다. Linux ARM64에서는 지원되지 않습니다 |
| `--notebook` | JupyterLab 환경을 추가합니다. Intel Mac에서는 지원되지 않습니다 |
| `--all` | `--analysis`, `--gpl`, `--notebook`, `--godot`과 함께 지구 원자료 처리용 `data` 의존성 그룹(`rasterio`, `geopandas`, `xarray` 등)까지 한 번에 설치합니다(원자료 다운로드 `--data`는 별도) |
| `--check` | 추가 설치 없이 현재 환경만 점검합니다 |

### 2. 환경 점검

```bash
uv run python tools/doctor.py
```

- 정상 설정 시 마지막 줄에 `필수 실패 0개, 주의 N개 (…초)`가 출력됩니다.
- 엔진 작업을 하지 않는다면 `[주의] Godot .NET … 없음` 경고는 무시해도 됩니다.
- 소요 시간: 약 10초 (MacBook Air M3 기준).

### 3. 작은 행성 하나 만들기

```bash
uv run gaia all --profile tiny
```

몇 초 안에 끝나는 테스트용 저해상도 프리셋(`tiny` 프로필)으로 행성 지도 → 강 유역 하나 → 걸어 다닐 3D 회랑 → 지구본까지 전 과정을 실행합니다.

- 정상 실행 시 마지막 줄에 `[전체] 끝: 1.2 s → …/out/earth`가 출력되며, `out/earth/` 아래에 `planet/`, `hero/`, `corridor/`, `globe/` 폴더가 생성됩니다.
- 소요 시간: 전체 약 3초 (MacBook Air M3 기준, C# 증분 빌드 확인 시간 포함. 첫 실행 시에는 전체 빌드가 먼저 진행됩니다).
- 노트북 기본 해상도인 `laptop` 프로필(`uv run gaia all --profile laptop`)은 시드 하나당 약 52~77초가 걸리고 최대 약 2.4~2.8 GB의 메모리를 사용합니다(MacBook Air M3 16 GB, 시드 10개 측정 기준).

### 4. 브라우저에서 결과 살펴보기

```bash
uv run gaia studio
```

- 로컬 웹 브라우저에 스튜디오(http://127.0.0.1:8765)가 열립니다. 왼쪽 패널에서 매개변수를 바꿔 행성을 생성하고, 오른쪽 탭에서 행성·유역 지도, 점수표, **진짜 지구와 비교** 결과, 방법 비교 화면을 확인합니다.
- 자세한 사용법은 [docs/studio.md](docs/studio.md)에 정리되어 있습니다.

### 5. 자주 쓰는 명령

```bash
uv run gaia --help                # 전체 명령과 옵션 도움말
uv run gaia compare run           # 기존 지형 생성 기법 10종과 동일 시드 비교 (docs/compare.md)
uv run gaia noise --profile tiny  # 같은 시드의 행성 전체를 노이즈만으로 생성해 Godot에서 비교 (docs/noise_world.md)
uv run gaia earth-ref             # 실제 지구 원자료 7종에서 비교 기준 파일(configs/reference/earth.json) 재생성
dotnet build Gaia.slnx            # C# 전체 솔루션 빌드 (생성기, CLI, 결과 그림, 엔진, 테스트)
dotnet test --solution Gaia.slnx  # C# 단위·골든 대조·출력 해시 회귀 테스트
uv run pytest -m "not slow"       # Python 빠른 통합·스튜디오 테스트 (전체 실행은 uv run pytest)
uv run ruff format . && uv run ruff check .
.tools/godot-net/Godot_mono.app/Contents/MacOS/Godot --path engine -e   # Godot 편집기 열기 (macOS)
```

- **시드와 결정론적 재현성:** 시드(`--seed`)는 난수 해시의 출발 번호입니다. 같은 운영체제와 CPU 아키텍처에서는 스레드 수를 바꿔도 바이트 단위로 동일한 결과 파일이 생성됩니다. 운영체제가 다르면 초월 함수(`exp`, `log`, `tan` 등)의 끝자리 차이로 미세한 수치 차이가 날 수 있습니다.
- **기존 기법 비교 (`gaia compare`):** 지형 생성 서베이 논문(Galin 외 2019)의 세 갈래(절차적 노이즈 수식, 침식 시뮬레이션, 실제 지형 패치 합성)에서 선정한 대표 기법 10종과 Gaia를 12.8 km 평면 격자에서 같은 시드·같은 지표로 비교합니다.
- **골든 테스트 (`tests/golden/`):** 초기 Python 생성기의 출력을 정답으로 저장해 두고 C# 생성기가 비트 단위까지 동일한 값을 내는지 검증하는 기준 데이터입니다.

---

## 무엇을 만드나

하나의 행성을 거시에서 미시까지 세 단계 배율로 이어서 계산합니다. 앞 배율의 계산 결과가 다음 배율의 경계조건과 지질 입력이 됩니다.

| 배율 | 단계 이름 | 다루는 크기 (`laptop` 프로필 기준) | 핵심 계산 내용 |
|---|---|---|---|
| 거시 | 행성 지도 (`L0`) | 지구 크기 구면 전체. 한 칸 약 19.5 km(서울 남북 길이의 약 3분의 2), 총 약 157만 칸 | 지각판 운동, 지각 두께·해수면, 융기 속도(땅이 솟아오르는 속도), 기후·바이옴을 계산하고 대륙 규모의 산맥과 큰 강줄기를 풉니다 |
| 중간 | 히어로 유역 (`L2`) | 한 변 32 km(서울만 한 정사각형), 한 칸 25 m(수영장 레인 길이), 총 약 164만 칸 | 행성에서 고른 강 유역 하나를 25 m 격자로 다시 풀어 정밀한 골짜기, 노출 지층, 토양, 2층 지하수면, 카르스트 동굴 높이를 결정합니다 |
| 미시 | 회랑 (`L3`) | 6 km × 1 km 구간(여의도 면적의 약 2배), 높이맵 2 m 간격 | 플레이어가 직접 걸어 다닐 3D 지형과 동굴 메시, 땅속 암석 볼륨을 미리 계산해 Godot 엔진용 파일로 저장합니다(베이킹/굽기) |

```mermaid
flowchart LR
    A["행성 지도 L0<br/>판 운동 → 융기 → 산맥과 큰 강"] --> B["히어로 유역 L2<br/>동일 물리 규칙으로 25 m 정밀 계산"]
    B --> C["회랑 L3<br/>2 m 높이맵 · 동굴 메시 · 지층 베이킹"]
    C --> D["Godot 뷰어<br/>지표·동굴 보행 및 단면 확인"]
    A --> E["3D 지구본<br/>행성 전체 레이어 탐색"]
    A --> F["점수표 & 실제 지구 비교<br/>물리 검증 및 지구 데이터 7종 대조"]
    B --> F
```

주요 용어는 [용어집](docs/glossary.md)에, 단계별 수식과 입출력 계약은 [docs/pipeline.md](docs/pipeline.md)에 정리되어 있습니다.

---

## 지원 환경

Python 선택 의존성 그룹마다 운영체제·아키텍처별 사전 빌드 패키지(wheel) 제공 범위가 달라 지원 옵션에 차이가 있습니다.

| 운영체제 | 기본 설치 | 선택 옵션 지원 범위 | 확인 상태 |
|---|---|---|---|
| Apple Silicon Mac | macOS 12 이상 | `--analysis`는 macOS 14 이상, `--gpl` 및 `data` 그룹은 macOS 15 이상 | 개발 기기에서 직접 확인 |
| Intel Mac | macOS 10.15 이상 | `--analysis`, `--notebook` 미지원(`numba` 등 휠 미제공). `--gpl` 및 `data` 그룹은 macOS 15 이상 | `uv --dry-run` 확인 |
| Windows 10/11 x64 | 지원 | 모든 옵션 지원 | GitHub Actions CI에서 검증 |
| Linux x86_64 (glibc 2.28+) | 지원 | 모든 옵션 지원 | GitHub Actions CI에서 검증 |
| Windows ARM64 | 지원 (x64 Python 에뮬레이션) | 모든 옵션 지원 | `uv --dry-run` 확인 |
| Linux ARM64 (glibc 2.28+) | 지원 | `--gpl` 미지원(`fastscapelib`, `topotoolbox` 휠 미제공) | `uv --dry-run` 확인 |

- 실기기 미검증 플랫폼은 `uv sync --locked --no-build --dry-run --python-platform <플랫폼>`으로 패키지 해결 여부를 검증했습니다.
- 생성기와 뷰어 실행에는 해당 플랫폼용 **.NET 10 SDK**와 **Godot 4.7.2 .NET 버전**이 별도로 필요합니다.
- Python 버전은 `fastscapelib`·`topotoolbox`의 바이너리 호환성에 맞춰 **3.13**으로 고정합니다([docs/conventions.md](docs/conventions.md) 11절).

---

## 저장소 폴더 구조

| 경로 | 설명 |
|---|---|
| `src/Gaia/` | C# 생성기 핵심 라이브러리. `Core/`(격자·설정·해시), `Planet/`(판·지각·융기·기후·바이옴·해양), `Geology/`(암석·3D 지층), `Hydro/`(물길·호수 물수지), `Landscape/`(정상상태 솔버·선상지·산사태 둑), `Subsurface/`(수면·토양·지하수·동굴망), `Hero/`, `Volume/`, `Bake/`, `Metrics/`, `Compare/`, `NoiseWorld/` 등으로 구성되며 `Runs.cs`가 실행 흐름을 묶습니다 |
| `src/Gaia.Cli/` | C# 명령줄 도구 (`planet`, `hero`, `bake`, `all`, `noise`, `compare`, `figures`) |
| `src/Gaia.Figures/` | C# 결과 시각화 모듈 (행성 지도, 지구본, 고도 분포, 히어로 지도, 지질 단면, 3D 조감도 PNG) |
| `src/gaia_studio/` | Python 로컬 웹 스튜디오, 실제 지구 비교(`earth.py`, `earthref.py`), 그리고 `gaia` 통합 CLI 진입점 |
| `engine/` | Godot 4.7.2 .NET 3D 뷰어 프로젝트(C#). 시작 화면에서 행성·노이즈 비교본 생성, 회랑 보행·동굴 탐험·단면 절단, 지구본 탐색 지원 ([engine/README.md](engine/README.md)) |
| `tests/` | Python 통합·스튜디오·엔진 테스트(`tests/test_*.py`), C# 단위·회귀 테스트(`tests/Gaia.Tests/`), 골든 데이터(`tests/golden/`) |
| `configs/` | 행성 설정(`planets/`: `earth`, `mars`, `small10`), 해상도 프로필(`profiles/`: `tiny`, `laptop`, `lab`), 실제 지구 비교 기준(`reference/earth.json`), 방법 비교 설정(`compare/`), 노이즈 비교본 설정(`noise/`), 데이터 학습 설정 자리(`learned/`) |
| `docs/` | 아키텍처, 파이프라인 수식 명세, 설계도, 사용 안내서, 변경 이력 |
| `analysis/` | 설계 근거 산출 및 데이터 탐색용 일회성 Python 연구 스크립트 ([analysis/README.md](analysis/README.md)) |
| `tools/`, `scripts/` | 환경 점검(`doctor.py`), 데이터 다운로드(`download_pilot.py`), 커널 벤치마크(`tools/ComputeBench`), 설치 스크립트 |
| `data/`, `out/` | 내려받은 원자료와 실행 결과물이 저장되는 폴더 (Git 추적 제외, [data/README.md](data/README.md)) |

루트의 `Gaia.slnx`에는 5개 C# 프로젝트(`Gaia`, `Gaia.Cli`, `Gaia.Figures`, `Gaia.Engine`, `Gaia.Tests`)가 등록되어 있으며, 실험용 GPU/SIMD 커널 벤치마크인 `tools/ComputeBench`는 솔루션 밖의 독립 프로젝트로 분리되어 있습니다.

---

## 문서 안내

새로 합류한 순서대로 읽기 좋게 배열했습니다.

| 문서 | 다루는 내용 |
|---|---|
| [용어집](docs/glossary.md) | 히어로 유역, 회랑, 정상상태 솔버, 카르스트 등 주요 용어와 코드 식별자 |
| [한 장 요약](docs/brief.md) | 프로젝트 목적, 3단계 스케일, 계산 원리, 코드 지도, 현재 구현 상태 전체 요약 |
| [코드베이스 구조와 작동 원리](docs/architecture.md) | 모듈 의존 구조, 4단계 파이프라인 핵심 수식, 검증 및 엔진 렌더링 원리 |
| [스튜디오 안내서](docs/studio.md) | 웹 브라우저에서 매개변수 조정, 지도 탐색, 실제 지구 데이터 7종과 비교하기 |
| [방법 비교](docs/compare.md) | 기존 지형 생성 기법 10종과 Gaia를 12.8 km 평면 격자에서 동일 시드로 비교하기 |
| [노이즈 비교본](docs/noise_world.md) | 행성 전체를 노이즈만으로 생성해 Godot의 회랑·지구본 화면에서 Gaia와 맞비교하기 |
| [엔진 뷰어](engine/README.md) | Godot 4.7.2 .NET 실행 방법, 보행·단면 칼·동굴 탐험 조작키, 청크 LOD와 충돌 구조 |
| [지구본 장면](engine/GLOBE.md) | 3D 지구본 뷰어의 조작법, 레이어 구성, `globe.json` 데이터 형식 |
| [함께 일하는 방법](CONTRIBUTING.md) | 브랜치 전략, 테스트·포맷 검사, PR 및 코드 리뷰 절차 |
| [개발 규칙](docs/conventions.md) | 폴더 의존 방향, 명명 규칙, 단위·정밀도, 결정론적 병렬화, 라이선스 격리 |
| [자연스러운 기술 한국어 기준](Humanize.md) | 문서와 화면 문구에서 피해야 할 번역투·억지 조어와 개선 기준 |
| [글쓰기 안내서](docs/writing.md) | 문장 개선 전후 예시, 문서 템플릿, 한국 지리 기반 크기 감각 기준표 |
| [생성 파이프라인 명세](docs/pipeline.md) | 전 단계의 수식, 상수, 입출력 필드 계약, 측정치 및 알려진 한계 |
| [설계도](docs/design/blueprint.md) | 무엇을 왜 이렇게 설계했는가 (확정 설계 원본) |
| [결정 기록](docs/design/decision_log.md) | 설계 확정 과정에서 검토한 대안과 기각 사유 기록 |
| [개발 단계](docs/roadmap.md) | 주차별 마일스톤, 역할 분담, 점검일 및 대체안 |
| [앞으로 도입할 기술](docs/future_tech.md) | 현재 한계별 차기 도입 기술 후보와 합격 기준 |
| [데이터 폴더 안내](data/README.md) | 실제 지구 원자료 7종의 다운로드·검증 방법, 주의사항, 출처 표기 |
| [지구 기준 파일 안내](configs/reference/README.md) | 스튜디오 비교용 요약 파일(`earth.json`) 생성 규칙과 라이선스 |
| [분석 스크립트 안내](analysis/README.md) | AfriSAR 레이더 및 전 지구 DEM 카탈로그 일회성 분석 스크립트 |
| [프로젝트 변경 기록](docs/history.md) | 주요 설계 변경, 버그 수정 수치, 병합 이력 연대기 |
| [C# 포팅 기록](docs/csharp_port.md) | 초기 Python 생성기를 C#으로 이식한 과정과 비트 단위 대조 결과 |
| [초기 설계 가이드](docs/guide/planet_guide.md) | 프로젝트 초기 구상 문서 (현재 설계와 다를 경우 `blueprint.md` 우선) |

---

## 라이선스

이 저장소의 자체 코드와 문서(그림·로고 포함)는 **MIT 라이선스**([LICENSE](LICENSE))로 배포됩니다. 저작권 표기와 라이선스 전문을 유지하면 사용·수정·재배포·상업적 이용이 모두 허용되며, 저작권자는 `Gaia contributors`입니다.

단, 아래 두 범주의 파일은 각 원본의 라이선스 조건을 따릅니다. 상세 목록과 라이선스 전문은 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)에 정리되어 있습니다.

- **외부 오픈소스에서 이식한 수치 함수 및 색상표:** `numpy`, `scipy`, `matplotlib`, `CPython`(`tomllib`, `difflib`)에서 옮겨 온 코드는 각 원본 라이선스(BSD-3-Clause, PSF, Apache-2.0 등) 고지를 유지합니다.
- **실제 지구 데이터셋에서 추출한 테스트 픽스처·집계 파일:** 예를 들어 `configs/pilot_basins.csv`와 `configs/reference/earth.json`의 일부 항목은 OCTOPUS 및 Global Aridity 데이터를 바탕으로 하므로 비상업 이용 조건(CC BY-NC-SA 4.0 등)이 적용될 수 있습니다. 원자료별 출처 표기 의무는 [data/README.md](data/README.md)를 참고하세요.
