# analysis/ — 설계 근거 및 데이터 탐색용 연구 스크립트

> 설계도([docs/design/blueprint.md](../docs/design/blueprint.md))에 수록된 "행성 반지름을 지구 크기로 고정한 근거", "30 m 레이더 DEM에서는 하천 오목도($\theta$)가 왜곡되어 측정된다" 같은 핵심 판단은 실제 데이터를 돌려 확인한 수치에 바탕을 둡니다. 이 폴더는 그 결정을 뒷받침하는 **일회성 연구·분석 스크립트**를 모아 둔 곳입니다. 생성기 본체(`src/Gaia`)나 웹 스튜디오(`src/gaia_studio`)는 이 폴더의 코드를 호출하지 않습니다.

---

## 직접 돌려 보기

별도 대용량 자료 없이 즉시 실행되는 스케일 사다리 계산 스크립트로 동작을 확인할 수 있습니다.

```bash
uv run python analysis/scale/scale_ladder_calcs.py
```

- 정상 실행 확인: 첫 줄에 `R_km g vesc_kms …` 헤더가 출력되고, 행성 반지름(6,371 km ~ 20 km)별 표면 중력·격자 간격·부동소수점 정밀도 표가 이어집니다. 첫 데이터 줄의 `d0_km(n=512)` 값 `19.546`이 `laptop` 프로필 행성 지도(`L0`)의 한 칸 간격(약 19.5 km)입니다.
- 소요 시간: 1초 이내.

`afrisar/`, `veg/` 및 `dem_catalog/bench_flow.py`를 실행하려면 먼저 `./scripts/setup.sh --analysis`로 `numba`와 `h5py`를 설치해야 하며(Intel Mac 미지원), AfriSAR 분석 스크립트에는 가봉 열대우림 레이더 원자료(약 15 GB, NASA Earthdata 계정 필요)가 필요합니다.

---

## 준수 규칙

- **산출된 수치는 설계 문서로 연결:** 분석 결과는 설계도(`docs/design/blueprint.md`) 및 초기 조사 기록(`docs/design/research/`)의 근거 수치로 반영하며, 아래 스크립트 표에 어떤 주장을 뒷받침하는지 명시합니다.
- **GPL 라이브러리 격리 구역:** `fastscapelib`, `topotoolbox`, `pysheds`, `richdem` 같은 GPL 라이선스 패키지는 라이선스 전염을 막기 위해 오직 이 `analysis/` 폴더 안에서만 import할 수 있습니다(`pyproject.toml`의 `ruff` `TID251` 규칙으로 강제).
- **생성기·스튜디오와의 단방향 분리:** `src/Gaia`와 `src/gaia_studio`는 이 폴더를 참조하지 않습니다. 프로덕션 파이프라인에 편입할 알고리즘은 C#으로 재작성해 단위 테스트와 함께 `src/Gaia`로 옮깁니다.
- **상대·공통 경로 사용:** 하드코딩된 로컬 절대 경로 대신 `gaia_studio.paths`의 `EXTERNAL`, `CACHE`, `DERIVED` 상수를 사용하며, 모든 스크립트는 저장소 루트에서 `uv run python analysis/<하위폴더>/<파일>.py` 형태로 실행합니다.

---

## 주요 레이더·수문 분석 용어

| 용어 | 설명 |
|---|---|
| AfriSAR TomoSAR | 2016년 NASA JPL 항공기가 가봉 열대우림 상공을 여러 고도로 비행하며 촬영한 3차원 단층 합성개구레이더 자료(수관 꼭대기부터 지면까지 고도별 반사 강도 수록) |
| Fourier / Capon 재구성 | 고도별 레이더 반사 프로파일을 복원하는 두 기법. Fourier는 수직 해상도가 8 m로 거친 대신 용량이 작고, Capon은 수직 해상도가 정밀한 대신 파일이 큼 |
| HH / HV 편파 | 레이더 송수신 편파 조합. HV 교차 편파는 나뭇가지와 잎이 얽힌 수관층에서 강하게 산란됨 |
| 지오코딩 (Geocoding) | 항공기 기준 경사 거리(slant range) 격자를 정칙 지리 좌표·미터 격자로 변환하는 작업 |
| HAND | 가장 가까운 배수 하천으로부터의 상대 고도(Height Above Nearest Drainage, `[m]`) |
| $\chi$ (카이) 분석 | 출구에서 상류로 거슬러 올라가며 집수 면적 거듭제곱으로 가중 적분한 거리($\chi$)에 대해 하천 고도를 도시해, 직선성이 가장 높은 오목도 $\theta$를 찾는 기법 |
| TWI (지형 습윤 지수) | 상류 집수 면적과 국소 경사로부터 토양이 물을 머금기 쉬운 정도를 추정한 지수 |
| RH95 | 지면으로부터 누적 레이더 반사 에너지의 95%에 도달하는 높이(수관 높이 대용치) |

---

## 하위 폴더 및 스크립트 목록

실행 명령은 저장소 루트 기준이며, 표의 `D/`는 `data/derived/`, `C/`는 `data/cache/afrisar/data/`를 뜻합니다. 1 MB 미만의 핵심 요약 결과만 각 폴더의 `results/`에 커밋합니다.

### 0. `river_fit/` — 진짜 강에서 잰 오목도와 가파름

생성기의 강 경사를 정하는 두 값(θ, k_s)이 진짜 강과 맞는지 봅니다. 유역 40곳 가운데 자료가 넉넉한 29곳을 씁니다. 맥북 에어 M3에서 27초 걸립니다.

| 스크립트 | 역할 | 입력 | 출력 |
|---|---|---|---|
| `fit_pilot.py` | 강들의 높이가 한 줄로 모이는 θ를 고르고, 깎이는 속도에 따라 k_s가 커지는 정도를 잼 | GLO-90, CHELSA, Global Aridity, OCTOPUS (`data/`) | 터미널 출력, 결과 JSON (이름을 주면) |

### 1. `afrisar/` — 가봉 TomoSAR 지형 및 수문 분석

| 스크립트 | 역할 | 입력 | 출력 | 뒷받침하는 설계 근거 |
|---|---|---|---|---|
| `extract.py` | 원자료 zip에서 필요한 `.h5`만 캐시로 추출 (`--fourier-only` 0.76 GB / 기본 4개 3.55 GB) | `data/external/afrisar/…1577.zip` | `C/*.h5` | 설계도 부록 A-2 용량 산정 |
| `bench_inzip_read.py` | 압축을 풀지 않고 `h5py`로 직접 읽는 속도 측정 | 원자료 zip | 터미널 출력 | 소형 배열은 zip 내 직접 읽기 가능(1.7~2.5 s), 대형 단층 블록은 압축 해제 필수(37.6 s) |
| `geocode.py` | 레이더 격자 내 `TerrainHeight`(SRTM)를 30 m 정칙 격자로 변환 | `C/<site>-tomo-fourier-hv.h5` | `D/afrisar/<site>_dem_30m.npz` | 부록 A-2 30 m 지오코딩 면적(로페 924 km², 라비 930 km²) |
| `profile_stats.py` | 반사 강도 문턱값 기반 지면·수관 상단 추정 | `C/*.h5` | `D/afrisar/<h5>_profile_stats.npz` | 6장 표: Fourier 상단은 8 m 단위로 양자화되어 정밀 수관 통계에 부적합 |
| `ground_canopy.py` | Capon HH 지면 피크와 HV 누적 95% 차이로 정밀 수관 높이 산출 | `C/lope-tomo-capon-hh/hv.h5` | `D/afrisar/lope_ground_canopy.npz` | 부록 A-2 SRTM 대비 지면 오프셋 및 ±15 m 산란 확인 |
| `hydro.py` | Priority-Flood+$\varepsilon$, D8, 유량 누적, 경사-면적 $\theta$ 회귀 | `D/afrisar/<이름>_dem_30m.npz` | `D/afrisar/<이름>_hydro.npz` | 부록 A-2: 30 m DEM 직접 회귀 시 $\theta = 0.07 \sim 0.13$(TomoSAR 지면 보정 후에도 0.07~0.08)으로 왜곡됨 |
| `chi.py` | 경계에 잘리지 않은 완전 유역 대상 300 m 평활 경사-면적 및 $\chi$ 분석 | `D/afrisar/<이름>_dem_30m.npz` | 터미널 출력 | 부록 A-2: 좁은 관측 띠 안에 20 km² 이상 완전 유역이 부족해 $\chi$ 구분력 확보 불가 |
| `ch4_reference.py` | 경사 히스토그램, 고도 백분위, 완전 유역 고도 적분(HI) 산출 | `D/afrisar/<site>_dem_30m.npz` | `results/<site>_ch4_reference.npz` | 부록 A-2 비교 기준값 및 스튜디오 지구 비교 탭 참조값 |
| `eco.py` | 30 m 격자 수관 높이와 HAND·경사·고도의 상관 분석 | `lope_ground_canopy.npz` 등 | `D/afrisar/lope_eco_30m.npz` | 개요 그림 (e) 수관-HAND 상관계수 $\rho = +0.30$ |
| `fig_overview.py` | 위 분석 결과를 2×3 패널 요약 그림으로 출력 | `D/afrisar/*`, `C/*capon-hv.h5` | `docs/figures/afrisar_overview.png` | 설계도 부록 A-2 경고 사례 요약 그림 |

### 2. `veg/` — 열대우림 식생 구조 파일럿

| 스크립트 | 역할 | 출력 | 뒷받침하는 설계 근거 |
|---|---|---|---|
| `afrisar_link.py` | `analysis/afrisar`의 수문·추출 모듈 공유 헬퍼 | — | 폴더 간 단일 연결점 유지 |
| `pilot_lope.py` | 수관 높이·지면 오프셋과 HAND·경사·TWI 회귀 및 TomoSAR 보정 DTM 생성 | `D/veg/lope_veg_pilot.npz`, `lope_tomo_dtm_dem_30m.npz` | 부록 A-2: 수관 높이 하위 5%가 13.7 m에서 절단되는 한계 확인 |
| `diag_range_artifact.py` | 레이더 입사각(거리)·경사에 따른 수관 높이 편향 진단 | `D/veg/lope_radar_diag.npz` | 부록 A-2: 근거리 44 m vs 원거리 26~30 m 촬영 기하 편향 규명 |
| `pilot2_detrended.py` | 거리 추세를 제거한 평탄지의 수관 높이·HV 전력과 HAND 관계 | `D/veg/lope_radar_detr.npz` | 부록 A-2: 관측된 상관의 약 절반이 촬영 기하 효과임을 분리 |
| `pilot3_fourier.py` | 로페·라비 두 지역에 동일한 Fourier HV 기준 적용 비교 | `D/veg/<site>_fourier_metrics.npz` | 부록 A-2: 하천 위 6 m 이내 저지대 평탄지의 저-HV 비율(43~48% vs 고지대 12%) |
| `exemplars.py` | 지면 정렬된 Capon HV 수직 프로파일의 k-means($K=5$) 군집화 | `results/lope_exemplar_profiles.npz` | 부록 A-2: 열대우림 수직 반사 구조 5개 대표 유형 도출 |

### 3. `dem_catalog/`, `scale/`, `legacy/`

| 스크립트 | 역할 | 필요 조건 | 뒷받침하는 설계 근거 |
|---|---|---|---|
| `dem_catalog/s3_list.py`, `s3_prefix_sum.py` | AWS 공개 S3 버킷 메타데이터만 순회해 GLO-90/30 전체 타일 수·용량 집계 | 인터넷 연결 | 설계도 6장: GLO-90(26,475개, 71.1 GB), GLO-30(589.1 GB) 실측 |
| `dem_catalog/opentopo_sum.py`, `cmr_granules.py` | OpenTopography S3 및 NASA CMR 메타데이터로 누락 타일·용량 교차 검증 | 인터넷 연결 | AWS GLO-30에서 누락된 코카서스 25개 타일이 OpenTopography(776.9 GB)에 존재함을 확인 |
| `dem_catalog/bench_flow.py` | $3600 \times 3600$(GLO-30 타일 1장 크기) 합성 격자의 수문·$\chi$ 처리 속도 측정 | `--analysis` | 타일당 약 3.3초 → 전 지구 단일 머신 처리 시 약 24시간 산출 |
| `scale/scale_ladder_calcs.py` | 행성 반지름별 중력, 격자 크기, `float32` 정밀도, 메모리 예산 계산 | 없음 | 설계도 3장 지구 크기(6,371 km) 채택 및 3단계 스케일 사다리 설계 |
| `scale/process_checks.py` | 사면 특성 길이, Heimsath 토양 두께, 선상지 경사비 등 기본 상수 타당성 점검 | 없음 | 설계도 4·5장 물리 상수 기본값 크기 검증 |
| `legacy/make_figures.py` | 초기 설계 가이드(`docs/guide/planet_guide.md`)용 삽화 22장 생성 | 없음 | 초기 가이드 1~8장 개념도 (`ruff` 검사 제외) |

---

## 전체 재현 실행 순서 (AfriSAR 원자료 보유 시)

```bash
# 1. 지형·수문 기본 분석 (Fourier HV 0.76 GB 추출)
uv run python analysis/afrisar/geocode.py lope rabi
uv run python analysis/afrisar/hydro.py lope rabi
uv run python analysis/afrisar/ch4_reference.py lope rabi
uv run python analysis/afrisar/chi.py lope rabi
uv run python analysis/veg/pilot3_fourier.py lope
uv run python analysis/veg/pilot3_fourier.py rabi
uv run python analysis/afrisar/profile_stats.py lope-tomo-fourier-hv.h5 0.3

# 2. 정밀 수관 높이 및 개요 그림 (Capon HH·HV 2.8 GB 필요)
uv run python analysis/afrisar/ground_canopy.py
uv run python analysis/afrisar/eco.py
uv run python analysis/afrisar/fig_overview.py --out docs/figures/afrisar_overview.png

# 3. 식생 편향 보정 및 군집화
uv run python analysis/veg/pilot_lope.py
uv run python analysis/afrisar/hydro.py lope_tomo_dtm
uv run python analysis/afrisar/chi.py lope_tomo_dtm
uv run python analysis/veg/diag_range_artifact.py
uv run python analysis/veg/pilot2_detrended.py
uv run python analysis/veg/exemplars.py

# 4. 테스트 픽스처(512×512 타일) 재생성
uv run python tools/make_tile512_fixture.py lope rabi
```

---

## 기록 시 유의할 알려진 세부 차이

- 설계도 부록 A-2 (6)에는 `512 × 512` 조각의 경사 상위 5%가 `0.373`, 고도 적분(HI)이 `0.29`라고 적혀 있으나, 이는 `ch4_reference.py`가 계산한 **로페 관측 띠 전체**의 통계입니다. 잘라 낸 `tests/fixtures/lope_tile512_30m.npz` 타일 단독 값은 경사 상위 5% `0.387`, 고도 적분 `0.207`입니다.
- macOS에서 `legacy/make_figures.py`를 다시 실행할 때 시스템 내부 폰트(`.Apple SD Gothic NeoI`)가 선택되면 수식의 마이너스 기호(`U+2212`)가 깨질 수 있어 `docs/guide/figures/`에는 초기 생성 원본 PNG를 그대로 유지하고 있습니다.
