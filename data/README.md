# data/ — 실제 지구 관측·모델 데이터 안내

> Gaia의 침식·기후 지표를 실제 지구와 동일한 기준으로 비교하고, 향후 하천·비탈 매개변수($\theta$, $k_s$, $S_{\text{crit}}$)를 관측 데이터에 맞춰 보정하기 위해 사용하는 실제 지구 원자료 폴더입니다. 대부분 파일럿 유역 40곳 주변과 전 지구 요약 격자로 구성되어 있으며 총용량은 약 4.5 GB입니다.
>
> **참고:** 스튜디오의 **진짜 지구와 비교** 탭은 이미 집계해 커밋해 둔 `configs/reference/earth.json`(43 kB)을 읽으므로, 일반 개발이나 비교 탭 확인만 할 때는 이 원자료를 내려받을 필요가 없습니다. `earth.json`을 재생성(`uv run gaia earth-ref`)하거나 `analysis/` 분석·매개변수 보정 작업을 맡은 경우에만 내려받습니다.

**원자료는 Git에 커밋하지 않습니다.** 공개 저장소 용량 제한뿐 아니라 데이터셋마다 재배포 라이선스 조건이 다르기 때문입니다. 이 폴더에서 Git이 추적하는 파일은 `README.md`와 `manifest.json` 두 개뿐이며(`.gitignore`의 `data/*`), 각자 스크립트로 내려받은 뒤 `manifest.json`의 파일 크기 및 SHA-256 해시로 동일성을 검증합니다.

---

## 직접 돌려 보기

```bash
uv run python tools/download_pilot.py            # 누락된 원자료 내려받기 (처음 실행 시 약 4.5 GB)
uv run python tools/download_pilot.py --verify-only
```

- 정상 완료 확인: 마지막 줄에 `검사 통과.`가 출력됩니다. 스크립트 자동 다운로드만 마친 상태에서는 `맞음 (크기): 62개`와 `없음 (손으로 받는 선택 자료, 문제 아님): 1개`가 표시됩니다. 선택 자료 1개는 NASA Earthdata 로그인이 필요한 가봉 AfriSAR 레이더 원자료(약 15 GB)이며, 수동으로 내려받아 `data/external/afrisar/`에 두면 63개 모두 일치로 표시됩니다.
- 소요 시간: 무결성 검사는 1초 이내, 다운로드는 네트워크 속도에 따라 다릅니다(중단 시 재실행하면 `.part` 파일부터 이어받음).
- 다운로드 스크립트 자체는 Python 표준 라이브러리만 사용합니다. 내려받은 래스터·벡터 파일을 Python에서 직접 읽으려면 `data` 의존성 그룹(`uv sync --inexact --group data`, macOS는 15 이상 필요)을 추가로 설치합니다.

---

## 주요 지형·공간정보 용어

| 용어 | 설명 |
|---|---|
| DEM (수치 고도 모델) | 지표면 고도를 정칙 격자 칸마다 기록한 수치 지도 |
| EGM2008 | 전 지구 평균 해수면을 중력장으로 정의한 해발 `0 m` 지오이드 기준면 (ETOPO 2022와 GLO-90이 공통 사용) |
| `pixel-is-point` | 격자 값이 칸 중앙 면적이 아니라 격자선 교차점의 고도를 뜻하는 표기 방식(타일 경계가 반 칸씩 어긋남) |
| WFS (Web Feature Service) | 지리 벡터 도형과 속성표를 웹으로 내려주는 OGC 표준 프로토콜 (OCTOPUS 다운로드에 사용) |
| $^{10}\text{Be}$ 유역 침식률 | 우주선(cosmic ray)이 지표 석영에 만든 베릴륨-10 동위원소 농도로 측정한 수천~수만 년 평균 유역 침식 속도 |
| `mm/kyr` | 1,000년당 깎인 두께(mm). `100 mm/kyr` = 1만 년에 `1 m` = `0.1 mm/yr` |
| `/vsizip/` | 대용량 `.zip` 압축을 디스크에 풀지 않고 내부 파일을 직접 스트리밍해 읽는 GDAL 가상 경로 기능 |

---

## 하위 폴더 구성

| 하위 폴더 | 보관하는 파일 | 삭제 시 복구 방법 |
|---|---|---|
| `pilot/` | 스크립트로 자동 다운로드 가능한 파일럿 원자료 6종 (약 4.5 GB) | `tools/download_pilot.py` 재실행 |
| `external/` | 계정 로그인이 필요해 수동으로 내려받는 원자료 (AfriSAR zip) | ORNL DAAC에서 수동 다운로드 |
| `derived/` | `analysis/` 연구 스크립트가 생성한 중간 집계·지오코딩 결과 | `analysis/` 스크립트 재실행 |
| `cache/` | 압축 해제 캐시 등 언제든 지워도 되는 임시 파일 | 실행 시 자동 재생성 |
| `logs/` | 다운로드 로그 기록 | 삭제 무방 |

코드에서는 하드코딩된 경로 대신 Python `gaia_studio.paths`(`PILOT`, `EXTERNAL`, `DERIVED`, `CACHE`)와 C# `Gaia.Core.Paths`(`Pilot`, `External`, `Derived`, `Cache`)를 통해 접근합니다. 대용량 데이터를 외장 디스크에 두려면 환경 변수 `GAIA_DATA=/외장경로/gaia-data`를 지정합니다.

---

## 데이터셋 상세 목록 (용량은 10진법 $1\text{ MB} = 10^6\text{ B}$ 기준)

| 경로 (`data/` 하위) | 데이터 내용 | 크기 | 제공처 | 라이선스 | 획득 방법 | 저장소 내 활용처 |
|---|---|---|---|---|---|---|
| `pilot/etopo/ETOPO_2022_v1_60s_N90W180_surface.nc` | 전 지구 육지+해저 통합 고도 (60초각, 적도 약 1.85 km) | 478.3 MB | NOAA NCEI | 퍼블릭 도메인 (CC0) | 자동 스크립트 | 결과 그림 고도 분포 곡선, 스튜디오 '진짜 지구와 비교' 행성 지표 |
| `pilot/chelsa/CHELSA_bio12_1981-2010_V.2.1.tif` | 1981~2010년 전 지구 연평균 강수량 (30초각, 약 1 km) | 349.3 MB | CHELSA V2.1 | CC0 / 출처 인용 | 자동 스크립트 | 스튜디오 '진짜 지구와 비교' 강수 분포·위도대 강수 |
| `pilot/aridity/Global-AI_ET0__annual_v3_1.zip` | 전 지구 연간 건조 지수(AI) 및 잠재 증발산(ET0) | 645.8 MB | figshare (Zomer 외) | CC BY 4.0 / 비상업 조건 병기 | 자동 스크립트 | 스튜디오 '진짜 지구와 비교' 건조 지대 비율·잠재 증발산 |
| `pilot/riveratlas/RiverATLAS_Data_v10.gdb.zip` | 전 세계 하천 구간 약 847만 개와 수문·지형 속성 | 2,506.5 MB | HydroSHEDS v1.0 | CC BY 4.0 (일부 열 ODbL) | 자동 스크립트 | 스튜디오 '진짜 지구와 비교' 하천 갈래비·내륙 유역·경사 |
| `pilot/octopus/crn_int_basins.geojson`, `crn_aus_basins.geojson` | $^{10}\text{Be}$ 유역 평균 침식률 5,673개 유역 폴리곤 | 281.6 MB | OCTOPUS v2 (WFS) | 보수적으로 CC BY-NC-SA 4.0 취급 | 자동 스크립트 | 파일럿 유역 선정 및 스튜디오 '진짜 지구와 비교' 침식률별 경사 |
| `pilot/octopus/pilot_basins.csv` | 선정된 파일럿 유역 40개 메타데이터 (`configs/pilot_basins.csv` 사본) | 6.7 kB | OCTOPUS 추출 | OCTOPUS 조건 승계 | 자동 스크립트 | GLO-90 타일 매핑 및 유역 비교 |
| `pilot/glo90/*.tif` (55개 타일) | 파일럿 유역 40곳을 덮는 90 m 육지 고도 타일 | 245.9 MB | Copernicus DEM (AWS) | Copernicus DEM 라이선스(고지문 필수) | 자동 스크립트 | 스튜디오 '진짜 지구와 비교' 유역 경사·기복·고도 적분 |
| `external/afrisar/Polarimetric_height_profile_1577.zip` | 가봉 Lope·Rabi 열대우림 항공 레이더(TomoSAR) 단면 | 15,105.1 MB | NASA ORNL DAAC | NASA 공개 데이터 (인용 권장) | 수동 로그인 다운로드 | `analysis/` 숲·지형 분석, 파생 통계는 스튜디오 비교 탭에서 참조 |

---

## 데이터셋별 전처리 주의사항

- **ETOPO 2022:** 위도 배열이 남극(`-89.99°`, 0번 행)에서 북극 방향으로 증가하므로 북쪽이 위인 지도로 그릴 때는 상하 반전이 필요합니다. 남극과 그린란드는 기반암이 아니라 빙상 윗면 고도입니다.
- **Copernicus GLO-90:** 별도 `nodata` 태그 없이 해수면이 `0`으로 채워져 있으며, `AREA_OR_POINT=Point`(`pixel-is-point`) 격자라 타일 경계가 반 칸씩 밀려 있습니다(`S24_00_E031_00`의 `-255.6 m`는 실제 노천 광산).
- **Global Aridity Index v3.1:** 저장된 건조 지수 정수값에 **`0.0001`을 곱해야** 실제 무차원 지수가 됩니다(GeoTIFF 스케일 태그 미기록). `65535`는 초다우 지역 포화값 또는 결측치입니다.
- **CHELSA bio12:** 값이 이미 **`mm/yr`** 단위이므로 `m/yr`로 바꿀 때는 `1000`으로 나눕니다(북위 84°까지 제공, `nodata = 65535`).
- **OCTOPUS v2:** 결측치가 `-9999.99`(`EBE_MMKYR`, `AREA`, `SLP_AVE`, `ELEV_AVE`) 및 `-99.99`(`GLA_PCNT`, 호주 레이어에는 열 자체 없음) 숫자로 들어 있으므로 반드시 먼저 필터링하고, 도형 연산 전 `make_valid`로 유효하지 않은 폴리곤(국제 301개, 호주 86개)을 보정합니다. 평균 경사(`SLP_AVE`)는 파일럿 40개 유역의 GLO-90 실측 경사(`m/m`)와 대조한 결과 약 875배 비율인 `m/km` 단위로 확인되어 `earthref.py`에서는 동일 기준 보정을 거쳐 비교합니다.
- **RiverATLAS v1.0:** 하천 경사는 `sgr_dk_rav` 열에 **`dm/km`(데시미터/km)** 정수로 저장되어 있어 `0`은 `0.1 m/km 미만`을 뜻합니다(음수 구간은 제외). 압축 해제 시 약 7 GB이므로 반복 조회 시 `data/cache/`나 파생 파일 활용을 권장합니다.
- **AfriSAR (ORNL DAAC 1577):** 18개의 HDF5 파일이 레이더 경사 거리(slant range) 좌표계로 저장되어 있어 각 픽셀의 위경도 배열로 지오코딩(`analysis/afrisar/geocode.py`)해 사용합니다.

---

## 의무 출처 표기 및 인용 문구

이 데이터에서 파생된 그림·보고서·기준 파일을 공개할 때는 아래 고지문을 반드시 포함합니다.

**Copernicus DEM GLO-90 (라이선스 제6조, 영문 원문 유지 필수):**
- 가공 산출물(경사·기복·유역 통계 등):
  > produced using Copernicus WorldDEM™-90 © DLR e.V. 2010-2014 and © Airbus Defence and Space GmbH 2014-2018 provided under COPERNICUS by the European Union and ESA; all rights reserved
- 원본 배포 시:
  > © DLR e.V. 2010-2014 and © Airbus Defence and Space GmbH 2014-2018 provided under COPERNICUS by the European Union and ESA; all rights reserved.
- 배포 문서 면책 조항:
  > The organisations in charge of the Copernicus programme by law or by delegation do not incur any liability for any use of the Copernicus WorldDEM™-90

**학술 인용 문헌:**
- **ETOPO 2022:** NOAA National Centers for Environmental Information (2022), *ETOPO 2022 15 Arc-Second Global Relief Model*, `doi:10.25921/fd45-gt74`
- **CHELSA:** Karger et al. (2017) *Scientific Data* 4:170122; Karger et al. (2021) EnviDat, `doi:10.16904/envidat.228.v2.1`
- **Global Aridity v3.1:** Zomer, Xu, Trabucco (2022) *Scientific Data* 9:409 (ZIP 내 Readme 비상업 이용 조건 병기)
- **RiverATLAS v1.0:** Linke et al. (2019) *Scientific Data* 6:283 (일부 속성 ODbL 1.0)
- **OCTOPUS v2:** Codilean et al. (2022) *Earth System Science Data* 14:3695–3713, `doi:10.5194/essd-14-3695-2022` (보수적으로 CC BY-NC-SA 4.0 적용)
- **AfriSAR:** Hawkins, Pinto, Lavalle, Hensley (2018) *AfriSAR: Polarimetric Height Profiles by TomoSAR, Lope and Rabi Forests, Gabon, 2016*, ORNL DAAC, `doi:10.3334/ORNLDAAC/1577`

---

## 무결성 검증 및 매니페스트 관리

```bash
uv run python tools/download_pilot.py --verify-only                 # 파일 크기 빠른 검증 (1초 이내)
uv run python tools/download_pilot.py --verify-only --verify-hash   # SHA-256 해시까지 정밀 검증
```

파일럿 유역 40개를 다시 뽑거나 원본 WFS 갱신에 맞춰 매니페스트를 새로 기록할 때(관리자 전용):

```bash
uv run python tools/download_pilot.py --reselect --write-manifest
```

갱신 후에는 `configs/pilot_basins.csv`와 `data/manifest.json` 두 파일을 함께 커밋합니다.
