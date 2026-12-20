# tests/fixtures — 테스트 및 비교용 고정 픽스처

이 폴더에는 자동화 테스트와 방법 비교 도구가 읽는 고정 기준 데이터(각 1 MB 이하)를 보관합니다. 실제 지형 고도 타일 2개와 전체 파이프라인 출력 해시 파일 1개가 커밋되어 있습니다.

---

## 1. 실제 지형 고도 조각: `lope_tile512_30m.npz`, `rabi_tile512_30m.npz`

가봉 로페(Lope)와 라비(Rabi) 열대우림의 30 m 격자 수치 고도 자료에서 결측값(`NaN`) 없이 잘라 낸 $512 \times 512$칸(약 $15.4\text{ km} \times 15.4\text{ km}$) 타일입니다.

- **현재 사용처:** 방법 비교 도구(`gaia compare`)의 예제 기반 합성 기법인 `quilting`이 예제 지형으로 읽습니다(`src/Gaia/Compare/CompareRunner.cs`의 `LoadExemplar`가 `"lope"`, `"rabi"` 이름을 이 경로로 연결하며 `CompareToolTests`에서도 함께 검증).
- **설계상 추가 활용처:** 합성 지형뿐 아니라 실제 지형의 불규칙한 기복 위에서도 수문 라우팅(`FillDepressions`, `D8`, `Accumulate`)이 깨지지 않는지 검증하는 기준 타일로도 활용할 수 있도록 준비해 둔 데이터입니다(설계도 7장 및 부록 A-2).

| 배열 키 | 형상 · 자료형 | 설명 |
|---|---|---|
| `z` | `(512, 512)` `float32` | 고도 `[m]`. 결측값(`NaN`) 없음. 행 방향은 남 → 북($y$ 증가), 열 방향은 서 → 동($x$ 증가) |
| `dx` | `float` | 격자 간격 `[m]` (`30.0`) |
| `x0`, `y0` | `float` | 첫 칸(행 0, 열 0)의 지역 직교 좌표 `[m]` (원점은 원본 관측 띠의 평균 위경도) |
| `lat0`, `lon0` | `float` | 지역 좌표 원점의 위도·경도 `[도]` |
| `src` | `str` | 추출한 원본 파생 파일명 (`lope_dem_30m.npz` 등) |
| `row0`, `col0` | `int` | 원본 DEM 격자 내 시작 행·열 인덱스 |

지역 좌표는 등거리 원통 근사식 $x = (\text{lon} - \text{lon}_0) \cdot R \cos(\text{lat}_0)$, $y = (\text{lat} - \text{lat}_0) \cdot R$ ($R = 6,378,137\text{ m}$, 라디안)을 따릅니다.

| 파일 | 원본 DEM 내 슬라이스 `(행, 열)` | 타일 내 고도 기복 |
|---|---|---|
| `lope_tile512_30m.npz` | `735:1247, 278:790` | 537 m |
| `rabi_tile512_30m.npz` | `272:784, 750:1262` | 112 m |

### 사용 시 주의사항

- `z` 값은 AfriSAR 데이터셋에 포함된 SRTM 기반 `TerrainHeight`이므로 **수관(숲 지붕) 높이가 섞인 표면 고도**입니다. 맨땅의 실제 경사 정답으로 쓰지 말고, 알고리즘이 실제 지형 데이터에서 안정적으로 동작하는지 검증하는 용도로만 사용합니다.
- 고도 기준면은 원자료에 따라 WGS84 타원체 기준 고도이므로 평균 해수면(지오이드) 기준 해발 고도와 수 m 이상 차이가 날 수 있습니다.

### 재생성 방법

```bash
uv run python analysis/afrisar/extract.py --fourier-only   # 원자료 zip에서 Fourier HV 2종 추출 (약 0.76 GB)
uv run python analysis/afrisar/geocode.py lope rabi         # data/derived/afrisar/<site>_dem_30m.npz 생성
uv run python tools/make_tile512_fixture.py lope rabi       # 결측 없는 최대 정사각형 중앙 512×512 추출
```

### 데이터 출처

Hawkins, B.P., N. Pinto, M. Lavalle, and S. Hensley. 2018. *AfriSAR: Polarimetric Height Profiles by TomoSAR, Lope and Rabi Forests, Gabon, 2016.* ORNL DAAC, Oak Ridge, Tennessee, USA. https://doi.org/10.3334/ORNLDAAC/1577 (NASA 공개 과학 데이터, 원자료 zip 약 15 GB는 `data/external/afrisar/`에 로컬 보관하며 Git 제외).

---

## 2. 파이프라인 출력 해시: `run_digest_tiny_seed0.json`

코드를 리팩터링하거나 최적화한 뒤 생성 결과가 의도치 않게 한 바이트라도 달라졌는지 자동으로 잡아내기 위한 회귀 테스트 기준 파일입니다. `tests/Gaia.Tests/RunDigestTests.cs`가 `earth` 행성 · `tiny` 프로필 · 시드 `0`으로 전체 파이프라인(`planet` → `hero` → `corridor` → `globe`)을 실행한 뒤 산출물마다 SHA-256 해시를 계산해 이 파일과 대조합니다.

- **포함 항목:** `{"상대 파일 경로": "SHA-256 해시"}` **133쌍**이 기록되어 있습니다. 순수 수치·메시 바이너리(`.npy`, `.bin`, `.u8`, `.glb`)만 해시 대상에 포함하며, 실행 시간·커밋 해시가 들어가는 `.json`과 압축 라이브러리 버전에 영향을 받는 `.png`·`.npz`는 제외합니다. (참고: `tiny` 시드 0의 히어로 유역에는 석회암이 노출되지 않아 `corridor/caves.glb`가 생성되지 않으며, 동굴·카르스트·닫힌 호수 경로는 `FeatureRunTests`에서 별도로 검증합니다.)
- **실행 플랫폼:** 초월 함수(`exp`, `log`, `pow`)의 마지막 비트가 운영체제 수학 라이브러리(`libm`)에 따라 달라지므로, 기준 해시를 생성한 **macOS ARM64**에서만 대조를 수행하고 다른 플랫폼에서는 테스트를 자동으로 건너뜁니다.
- **의도적으로 출력을 변경했을 때:** 알고리즘이나 기본 설정을 수정해 산출물이 달라지는 것이 정상인 PR에서는 아래 명령으로 해시 파일을 갱신해 함께 커밋하고, PR 본문에 변경 사유를 적습니다.

```bash
GAIA_UPDATE_DIGEST=1 dotnet test --solution Gaia.slnx
```
