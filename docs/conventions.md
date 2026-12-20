# Gaia 개발 규칙 (Conventions)

> 여러 팀원이 같은 저장소를 개발할 때 명명 방식이나 물리 단위가 엇갈리거나, 동일한 설정에서도 실행 환경마다 결과가 달라지는 문제를 막기 위한 기술 규칙입니다. 각 규칙마다 왜 필요한지와 어겼을 때 깨지는 부분을 함께 적었습니다. 일상 협업 흐름(브랜치, PR, 리뷰)은 [CONTRIBUTING.md](../CONTRIBUTING.md)를, 문체 기준은 [CLAUDE.md](../CLAUDE.md)와 [Humanize.md](../Humanize.md)를 참고하세요.

---

## 한눈에 보기

| 항목 | 핵심 규칙 | 관련 절 |
|---|---|---|
| 프로젝트 이름 | 저장소·폴더·CLI 명령 이름은 `gaia`. C# 네임스페이스는 `Gaia`, Python 패키지 이름은 `gaia_studio` | 2절 |
| C# 환경 | .NET SDK 10 (`global.json`), `net10.0`. 생성기 `src/Gaia`, CLI `src/Gaia.Cli`, 결과 그림 `src/Gaia.Figures`, 엔진 `engine/`, 테스트 `tests/Gaia.Tests`. NuGet 잠금 파일(`packages.lock.json`) 커밋 필수 | 1·11절 |
| Python 환경 | 웹 스튜디오·지구 비교·통합 테스트·분석 도구용. Python 3.13 고정(`.python-version`), `uv`로만 관리하며 `uv.lock` 커밋 필수 | 11절 |
| 식별자와 언어 | 코드 식별자(변수·함수·클래스·파일·설정 키)는 영어, 주석·docstring·문서·커밋·PR은 한국어(`README.md`와 엔진 문서 첫 문단만 영문 요약 병기) | 13절 |
| 포맷과 린트 | C#은 `dotnet format`(`.editorconfig`, 경고는 모두 오류 처리), Python은 `ruff format` + `ruff check`(한 줄 최대 100자). CI 통과 필수 | 5절 |
| 물리 단위 | 내부 계산은 SI 기본 단위에 시간만 연(`yr`)을 결합해 통일(`m`, `yr`, `m/yr`, `m³/yr`, `kg/m³`, 라디안). `km`·`mm/yr`·`°`는 입출력 경계에서만 변환 | 3절 |
| 구면 격자 | 큐브스피어 6면 격자. `n`은 면 한 변의 칸 수, 전체 칸 수 `6·n²`, 칸 인덱스 `c = f·n² + j·n + i` | 4절 |
| 경로와 데이터 | 절대 경로 하드코딩 금지(`Gaia.Core.Paths`, `gaia_studio.paths` 사용). `data/`, `out/`, `engine/baked/`는 Git 제외, 커밋 바이너리는 파일당 1 MB 이하 | 8절 |
| 라이선스 격리 | 자체 코드·문서는 MIT(`LICENSE`), 외부 이식 코드·추출 데이터는 `THIRD_PARTY_NOTICES.md`에 고지. GPL 패키지는 `analysis/` 안에서만 import 허용(`ruff` `TID251` 강제) | 9절 |
| 결정론적 재현성 | 모든 난수는 시드를 받는 정수 해시(`Gaia.Core.Hashing`)로만 생성(`System.Random` 금지). 병렬화는 순서 독립적인 `Gaia.Core.Parallelism`만 사용 | 5·6절 |
| Git 협업 | `main` 직접 푸시 금지. `종류/설명` 브랜치 → PR → 리뷰 1명 승인 + CI 통과 → Squash Merge. 커밋 메시지는 `종류(범위): 한국어 요약` | 10절 |

---

## 1. 폴더 구조와 의존 방향

```text
gaia/
├── Gaia.slnx                   C# 솔루션 (Gaia, Gaia.Cli, Gaia.Figures, Gaia.Engine, Gaia.Tests)
├── Directory.Build.props, global.json, .editorconfig   C# 공통 빌드·스타일 설정
├── LICENSE, THIRD_PARTY_NOTICES.md                     MIT 라이선스 및 외부 코드·데이터 고지
├── src/
│   ├── Gaia/                   생성기 핵심 라이브러리 (C#, Godot 및 외부 NuGet 무의존)
│   │   ├── Core/               큐브스피어·들로네 보간·거리·상수·해시·노이즈·설정·병렬화·경로
│   │   ├── IO/                 .npy·.npz·JSON·TOML 입출력
│   │   ├── Numerics/           NumPy·SciPy 호환 결정론적 수치 루틴 (KD-tree, 필터, FFT, 쌍별 합산)
│   │   ├── Planet/             사슬 1과 기후·해양: 판·지각·해수면·융기·기후·빙하·바이옴·해양 필드
│   │   ├── Geology/            사슬 2 암석: 암석 12종 물성표, 3D 층서 템플릿·습곡·변성 기둥
│   │   ├── Hydro/              수문: Priority-Flood 웅덩이 메우기, D8 라우팅, 유량 누적, 호수 물수지
│   │   ├── Landscape/          정상상태 솔버, 선상지, 산사태 둑·충적 평지, 호수 분지, 아격자 기복
│   │   ├── Subsurface/         사슬 3 내부: 수면, 토양·맨 암반, 2층 지하수면, 복류 하천, 동굴 통로망
│   │   ├── Hero/               히어로 유역 후보 탐색, L0 경계 연결·재계산, 평면 히어로
│   │   ├── Volume/             임의 3D 좌표 질의 함수(HeroVolume) 및 대표점→칸 중심 보간
│   │   ├── Bake/               묶음(Bundle) 입출력, 회랑 높이맵·프랙탈 디테일·동굴 메시·지구본 베이킹
│   │   ├── Metrics/            점수표(Scorecard) 및 배수망·고도 분포 지표
│   │   ├── Compare/            기존 평면 지형 생성 기법 10종과의 정량 비교 (docs/compare.md)
│   │   ├── NoiseWorld/         동일 시드·크기 노이즈 전용 대조 행성 생성기 (docs/noise_world.md)
│   │   └── Pipeline.cs, Runs.cs, RunFolder.cs   파이프라인 단계 조합 및 실행 폴더 관리
│   ├── Gaia.Cli/               C# 콘솔 진입점 (planet · hero · bake · all · noise · compare · figures)
│   ├── Gaia.Figures/           C# 결과 그림 PNG 렌더링 (ScottPlot · SkiaSharp · PureHDF)
│   └── gaia_studio/            Python 로컬 웹 스튜디오, 실제 지구 비교(earth*.py), gaia 통합 CLI
├── engine/                     Godot 4.7.2 .NET 3D 뷰어 프로젝트 (시작 화면 생성·회랑 보행·지구본)
├── tests/                      Python 통합 테스트(test_*.py), C# 테스트(Gaia.Tests/), 골든 데이터(golden/)
├── analysis/                   설계 근거 산출용 일회성 Python 연구 스크립트 (GPL 도구 허용 구역)
├── tools/, scripts/            환경 점검(doctor.py), 데이터 다운로드(download_pilot.py), ComputeBench, 설치 스크립트
├── configs/                    planets/(earth·mars·small10), profiles/(tiny·laptop·lab), reference/(earth.json),
│                               compare/(방법 비교), noise/(노이즈 비교본), learned/(데이터 보정값 자리)
├── docs/                       아키텍처, 파이프라인 명세, 설계도, 안내서, 변경 기록, 라이선스 원문
└── data/, out/, .tools/        (Git 제외) 내려받은 지구 원자료, 생성 산출물, 로컬 Godot 실행 파일
```

### 단방향 의존 규칙

`src/Gaia/` 내부 폴더 간 참조는 순환 의존이 생기지 않도록 아래 화살표의 왼쪽에서 오른쪽으로만 허용합니다.

```text
Core, IO, Numerics → Planet, Geology, Hydro → Landscape → Subsurface → Hero, Volume → Bake → Runs, Compare, NoiseWorld
```

- **`Metrics` / `Compare` / `NoiseWorld`:** `Metrics`는 `Pipeline`에서 점수표를 만들 때만 호출합니다. `Compare`(평면 기법 비교)와 `NoiseWorld`(행성 전체 노이즈 대조군)는 본 파이프라인이 참조하지 않는 독립 대조 모듈이며 `Core`·`Bake` 등의 공통 유틸리티만 재사용합니다.
- **CLI, 결과 그림, 엔진 분리:** `src/Gaia.Cli`와 `engine/`은 `src/Gaia`를 참조하지만 `src/Gaia`는 둘을 알지 못합니다. 네이티브 그래픽 라이브러리(`SkiaSharp`)가 들어가는 `src/Gaia.Figures`는 `Gaia.Cli`와 테스트에서만 참조하여 Godot 엔진 빌드에 불필요한 네이티브 의존성이 섞이지 않게 합니다.
- **순수 계산과 파일 I/O 분리:** 과학 계산 함수는 메모리 배열만 입출력으로 받고 디스크를 직접 읽거나 쓰지 않습니다. 파일 저장은 `IO/`·`Bake/`·`Runs.cs`·`NoiseRuns.cs`(`Compare`는 자체 결과 폴더)에서만 처리하여 단위 테스트와 엔진 내장 실행이 동일한 순수 함수를 공유합니다.
- **라이선스 경계:** `src/gaia_studio`는 `analysis/`를 절대 import하지 않습니다(`analysis/`는 GPL 패키지가 허용된 구역이므로 참조 시 라이선스 격리가 깨짐).

---

## 2. 명명 규칙과 수식 기호

C# 스타일 규칙은 루트 `.editorconfig`에 정의되어 있으며 경고를 오류(`TreatWarningsAsErrors`)로 처리해 빌드 시 강제합니다.

| 대상 | 규칙 | 예시 |
|---|---|---|
| C# 클래스·메서드·속성·상수 | `PascalCase` (메서드는 동사로 시작) | `Depressions.FillDepressions`, `CellGraph`, `SecondsPerYear` |
| C# `private` 인스턴스 필드 | `_camelCase` | `_baseStem`, `_stages` |
| C# 지역 변수·매개변수 | 수식 기호(`z`, `Q`, `k_s`) 및 일반 `camelCase` 허용 | `z`, `Q`, `k_s`, `nCells` |
| Python 모듈·함수·변수 | `snake_case` | `load_bundle`, `compare_run` |
| 묶음 필드·TOML 설정 키·파일명 | `snake_case` (C#과 Python이 동일 문자열로 공유) | `z_m`, `is_ocean`, `rivers.min_discharge_m3_per_s` |
| 불리언 식별자 | C# `Is`·`Has`, Python·필드 `is_`·`has_` 접두어 권장 | `Corridor.HasBeds`, `is_ocean` (기존 등록 필드 `bare_rock`, `fan`, `dam`, `lake_closed`, `not_steady`는 하위 호환 유지) |
| 테스트 파일 및 함수 | C# `tests/Gaia.Tests/<모듈>/<대상>Tests.cs`, Python `tests/test_<대상>.py` | `Core/CubesphereTests.cs`, `test_cli.py` |
| Git 브랜치 | `종류/짧은-영어-설명` | `feat/noise-world`, `fix/seam-areas` |

### 표준 수식 기호와 기본 단위

기본 단위와 다를 때만 변수·키 이름 끝에 단위를 명시합니다(예: 백만 년 단위인 `ocean_age_myr`, km 단위인 `hack_coefficient_km`).

| 기호 | 코드 표기 | 물리적 의미 | 내부 기본 단위 |
|---|---|---|---|
| $z$ | `z` | 해수면 기준 고도 | `m` |
| $Q$, $Q_s$ | `Q`, `Qs` | 연간 물 유량 / 퇴적물 유량 | `m³/yr` |
| $A$ | `A` | 칸 면적 또는 상류 집수 면적 | `m²` |
| $S$, $S_{\text{crit}}$ | `S`, `s_crit` | 지형 경사(높이 차 ÷ 수평 거리) / 암석별 임계 경사 | `m/m` (무차원) |
| $k_s$, $\theta$ | `k_s`, `theta` | 하천 가파름 계수 / 하천 오목도 지수 | $Q$ 단위 정합 / 무차원 |
| $U$, $P$, $d$ | `U`, `P`, `d` | 융기 속도 / 연강수량 / 이웃 칸 간 거리 | `m/yr`, `m/yr`, `m` |

---

## 3. 단위와 부동소수점 정밀도

- **내부 SI + `yr` 통일:** 모든 내부 물리 계산은 `m`, `yr`, `m/yr`, `m³/yr`, `kg/m³`, 라디안을 사용합니다(`mm/yr`, `km`, `°`는 설정 파싱이나 시각화 출력에서만 변환). 공개 메서드의 문서 주석에는 반드시 `[m]`, `[m³/yr]`처럼 단위를 명시합니다.
- **솔버와 수문 라우팅은 `double`(`float64`):** 웅덩이 메우기가 부여하는 미세 배수 기울기($\varepsilon = 10^{-3}\text{ m}$)가 단정밀도(`float32`, 유효숫자 약 7자리)에서는 반올림으로 소실되어 가짜 웅덩이를 만듭니다. 따라서 솔버 고도와 웅덩이 채우기 연산은 반드시 `double`(유효숫자 약 16자리)로 수행합니다.
- **엔진 베이킹 산출물은 `float`(`float32`):** Godot 공식 단정밀도 빌드에 맞춰 높이맵(`.bin`)과 메시는 `float32`로 저장하며, 테스트 비교 역시 `float32` 정밀도 한계에 맞춰 검증합니다.

---

## 4. 격자와 좌표계

- **큐브스피어 인덱싱 (`Gaia.Core.Cubesphere`):** 면 번호 `f`(0~5), 면 한 변 칸 수 `n`, 면 내부 좌표 `i`(u 방향, 0~n−1)·`j`(v 방향, 0~n−1)에 대해 전역 칸 번호는 `c = f·n² + j·n + i`, 면 위 정규화 중심 좌표는 `a_i = -1 + (2i + 1)/n`입니다. 오른손 면 기저(`FaceU × FaceV = FaceN`)를 매니페스트에도 그대로 기록해 생성기와 엔진 사이의 면 방향 불일치를 막습니다.
- **1차원 평탄 배열:** 모든 구면·평면 필드는 길이 `N`인 1차원 배열로 다루며, 면별 접근이 필요할 때만 `[f, j, i]`로 재해석합니다. 구면 내부 연산은 위경도 대신 3D 단위 벡터를 사용합니다.
- **엔진 지역 좌표계 (`Gaia.Bake`):** `float32` 정밀도 손실을 막기 위해 회랑 기준점을 원점으로 삼는 지역 직교 좌표계(`X = 동`, `Y = 위`, `Z = 남`, 단위 `m`)로 변환해 굽습니다.

---

## 5. 코딩 스타일, 병렬화, 예외 처리

- **명시적 수치 타입:** `.editorconfig` 규칙에 따라 `int`, `double`, `float` 등 기본 수치형과 배열 선언에는 `var` 대신 명시적 타입을 적어 정밀도가 코드에서 즉시 드러나게 합니다. 중괄호는 한 줄 분기에도 항상 사용하며 `nullable` 검사를 켭니다.
- **결정론적 병렬화 (`Gaia.Core.Parallelism`):** 부동소수점 덧셈은 연산 순서가 바뀌면 마지막 비트가 달라집니다. 따라서 `.NET`의 `Parallel.For`를 직접 호출하지 않고 `Parallelism`의 `For`·`ForChunks`·`ForLevels`만 사용합니다.
  - `profile.compute.numba_threads` 설정을 준수하고 중첩 병렬 호출 시 내부 루프는 단일 스레드로 실행합니다.
  - 워커 예외 발생 시 `AggregateException`으로 감싸지 않고 원본 예외를 그대로 다시 던져 스레드 수와 무관하게 동일한 예외 타입을 보장합니다.
  - 합산·축약 연산은 병렬 경쟁 없이 고정된 순서(예: `NpReduce` 쌍별 합산)로만 수행하고, 동일 고도 타이브레이킹은 항상 칸 인덱스 순서로 결정합니다.
- **친절한 한국어 예외 메시지:** 잘못된 입력에는 무엇이 틀렸는지, 받은 값, 해결 방법을 담은 한국어 예외(`ArgumentException`, `InvalidDataException`, `RunError`, Python `ValueError`)를 던집니다. Release 빌드에서 제거되는 `Debug.Assert`나 Python `assert`는 내부 불변식 확인에만 쓰고 사용자 입력 검증에는 쓰지 않습니다.

---

## 6. 재현성과 실행 폴더 무결성

- **설정 외부화 및 해시 (`Config.Digest`):** 상수는 코드에 하드코딩하지 않고 `configs/`의 TOML에서 읽습니다. `manifest.json`에는 커밋 해시, 미커밋 수정 여부(`git_dirty`), 전체 설정, 시드가 기록됩니다. `config_digest`는 산출물을 바꾸지 않는 스레드 수(`profile.compute.numba_threads`, `Config.DigestIgnoredKeys`와 Python `DIGEST_IGNORED_KEYS` 동기화)를 제외한 12자리 설정 해시입니다.
- **단계 간 계보 추적 (`parent`):** `hero`, `corridor`, `globe` 매니페스트는 입력으로 읽은 상위 묶음의 표지(`kind`, `config_digest`, `seed`)를 기록합니다. 상위 단계를 같은 실행 폴더에 다시 쓰면 `RunFolder`가 이전 하위 단계 폴더를 자동으로 삭제해 서로 다른 시드·설정의 결과가 섞이는 일을 원천 차단합니다.

---

## 7. 자동화 테스트 체계

- **2계층 테스트:**
  1. **C# 테스트 (`tests/Gaia.Tests/`, xUnit v3, `dotnet test --solution Gaia.slnx`):** 모듈별 단위·골든 비트 대조 테스트, `tiny` 시드 0 산출물 133개 파일의 SHA-256 회귀 테스트(`RunDigestTests`, 의도적 출력 변경 시 `GAIA_UPDATE_DIGEST=1`로 갱신), 그리고 `tiny` 기본 시드에서 발생하지 않는 카르스트 복류·싱크홀 동굴·닫힌 내륙 호수를 메모리에 강제 활성화해 물리 불변식을 검증하는 `FeatureRunTests`로 구성됩니다.
  2. **Python 통합 테스트 (`tests/test_*.py`, pytest, `uv run pytest`):** CLI 실행 흐름, 스튜디오 HTTP API 및 진행률 파서, 실제 지구 비교(`test_earth.py`), 필드 표 일치성(`test_fields_table.py`), Godot 헤드리스 스모크 테스트(`test_engine.py`)를 수행합니다.
- **pytest 마커:** 별도 C# 프로세스를 추가 실행하는 5개 테스트에는 `slow` 마커가 붙어 있어 빠른 로컬 확인 시 `uv run pytest -m "not slow"`로 건너뛸 수 있으며(CI는 전체 실행), Godot 바이너리가 필요한 엔진 테스트에는 `godot` 마커가 붙어 있습니다.

---

## 8. 데이터 관리와 라이선스

- **데이터 폴더 (`data/`, Git 제외):** 자동 다운로드 원자료는 `data/pilot/`, 수동 다운로드 자료(AfriSAR)는 `data/external/`, 중간 분석 결과는 `data/derived/`, 임시 파일은 `data/cache/`에 두며 `GAIA_DATA` 환경 변수로 외장 디스크 경로를 지정할 수 있습니다.
- **라이선스 준수:**
  - 자체 코드와 문서는 **MIT 라이선스**(`LICENSE`, `Gaia contributors`)입니다.
  - 외부에서 이식한 허용형 오픈소스 코드(MIT, BSD, Apache-2.0, PSF)는 파일 상단 주석과 `THIRD_PARTY_NOTICES.md` 2절에 기록하고 라이선스 원문을 `docs/licenses/`에 보관합니다.
  - **GPL 도구(`fastscapelib`, `topotoolbox`, `pysheds`, `richdem`)**는 `analysis/` 내부에서만 사용하며, 비상업 연구용 코드(Tzathas 2024 등)는 소스를 참조하지 않고 논문 수식만 자체 구현합니다.
  - `src/Gaia` 핵심 라이브러리는 외부 NuGet 패키지를 하나도 쓰지 않으며, 주변 프로젝트의 NuGet 패키지(`ScottPlot`, `SkiaSharp`, `GodotSharp`, `xunit.v3`, `ILGPU`)도 모두 MIT 호환 허용형 라이선스만 사용합니다.

---

## 9. Git 협업, Python 의존성 그룹, Godot 실행 규칙

- **브랜치 보호 및 CI:** `main`은 PR + 리뷰 1명 승인 + CI 통과 후 Squash Merge로만 병합합니다. GitHub 브랜치 보호 규칙에 등록하는 CI 체크 이름은 `.github/workflows/ci.yml`의 작업 이름인 `린트 (ruff)`, `C# 빌드·대조 시험`, `테스트 (ubuntu-latest)`, `테스트 (windows-latest)`, `테스트 (macos-15)`입니다.
- **Python 의존성 그룹 (`pyproject.toml`):** 플랫폼별 wheel 미제공 패키지로 인해 기본 설치가 막히지 않도록 기본(`numpy`, `scipy`)과 `dev`(`pytest`, `ruff`, `hypothesis`, `matplotlib`, `pillow`)만 기본 설치(`uv sync`)에 포함합니다.
  - `analysis`: `pyflwdir`, `landlab`, `numba`, `h5py` (`setup.sh --analysis`)
  - `data`: `rasterio`, `geopandas`, `xarray`, `pyogrio` 등 — **`gaia earth-ref`(`src/gaia_studio/earthref.py`)가 실제 지구 원자료에서 `configs/reference/earth.json`을 생성할 때 사용** (`setup.sh --all` 또는 `uv sync --inexact --group data`)
  - `gpl`: `fastscapelib`, `topotoolbox` (`setup.sh --gpl`, `analysis/` 전용)
  - `notebook`: `jupyterlab` (`setup.sh --notebook`)
  - 선택 그룹을 수동으로 추가 설치할 때는 기존에 깔린 다른 선택 그룹이 지워지지 않도록 반드시 `--inexact` 플래그(`uv sync --inexact --group <이름>`)를 붙입니다.
- **Godot 4.7.2 .NET 버전 규칙 (`engine/`):** 모든 노드 스크립트는 파일명과 동일한 `partial` 클래스로 작성하고, 물리·과학 계산은 `src/Gaia`에만 두어 CLI와 엔진 내장 생성이 바이트 단위로 동일한 결과를 내게 합니다. 터미널·스크립트에서 Godot를 실행할 때는 로컬 편집기 설정 보호를 위해 반드시 `--headless`와 `HOME="$(mktemp -d)"`를 함께 사용합니다.

---

## 10. 문서화 원칙

- 문서와 화면 문구는 [CLAUDE.md](../CLAUDE.md)와 [Humanize.md](../Humanize.md)의 자연스러운 기술 한국어 기준을 따르며, 코드 변경으로 동작이나 수치가 달라지면 같은 PR에서 관련 문서도 함께 갱신합니다.
- 설계 기준의 우선순위는 [docs/design/blueprint.md](design/blueprint.md) > [docs/pipeline.md](pipeline.md) > [docs/guide/planet_guide.md](guide/planet_guide.md)입니다.
