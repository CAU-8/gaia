# 외부 코드 및 데이터 라이선스 고지 (Third-Party Notices)

> 이 저장소의 자체 코드와 문서는 MIT 라이선스로 자유롭게 사용·수정·재배포할 수 있습니다. 다만 외부 오픈소스 프로젝트에서 이식한 일부 수치 함수·색상표와 실제 지구 데이터셋에서 추출한 파일은 각 원본의 라이선스 조건을 따릅니다. 새로운 외부 코드나 데이터를 추가할 때의 규칙은 [docs/conventions.md](docs/conventions.md) 9절을 참고하세요.

## 1. 이 저장소의 기본 라이선스

- **라이선스:** MIT 라이선스 ([LICENSE](LICENSE)) — 저작권 고지와 라이선스 전문을 함께 유지하면 누구나 복제·수정·재배포·상업적 이용을 할 수 있으며, 작성자는 별도의 보증 책임을 지지 않습니다.
- **적용 범위:** 저장소의 자체 C#·Python 코드, 문서, 다이어그램·그림, 스튜디오 로고(`src/gaia_studio/static/logo.gif`). 단, 아래 3절에 명시된 외부 유래 데이터 파일은 각 원자료의 조건을 따릅니다.
- **저작권자:** `Gaia contributors` (Git 커밋 기록에 등록된 모든 기여자).

아래 2절에 나열된 허용형 오픈소스 라이선스(BSD-3-Clause, PSF-2.0, Apache-2.0, CC0 등) 코드는 원저작권 고지와 라이선스 전문([docs/licenses/](docs/licenses/))을 보존하는 조건으로 MIT 저장소에 함께 포함할 수 있습니다.

---

## 2. 외부 오픈소스에서 이식한 코드와 색상표

C# 생성기는 초기 Python 생성기가 남긴 골든 파일(`tests/golden/data/`)과 비트 단위까지 일치하는 결과를 내야 하므로, 일부 수치 연산과 파서는 `numpy`, `scipy`, `CPython` 표준 라이브러리의 연산 순서와 상수표를 그대로 C#으로 이식했습니다. 시각화와 지형 텍스처에 쓰는 색상표는 `matplotlib`의 색상 배열을 옮겨 왔습니다.

| 저장소 파일 | 이식 원본 | 라이선스 및 저작권자 | 라이선스 원문 |
|---|---|---|---|
| `src/Gaia/IO/Toml.cs` | CPython 3.13 `Lib/tomllib` (`tomli` 기반 TOML 파서) | MIT, Taneli Hukkinen | 파일 상단 주석 |
| `src/Gaia/Numerics/NpUfunc.cs` | NumPy 2.5.3 `tanh` 다항식·16구간 상수표 (`loops_hyperbolic.dispatch.cpp.src`, Intel SVML 유래) | BSD-3-Clause, NumPy Developers | [numpy_license.txt](docs/licenses/numpy_license.txt) |
| `src/Gaia/Numerics/NpReduce.cs` | NumPy 쌍별 합산(pairwise sum) 루틴 (`loops_utils.h.src`) | BSD-3-Clause, NumPy Developers | [numpy_license.txt](docs/licenses/numpy_license.txt) |
| `src/Gaia/Numerics/Interp.cs` (`Brentq`) | SciPy 근 탐색 알고리즘 `optimize/Zeros/brentq.c` | BSD-3-Clause, SciPy Developers | [scipy_license.txt](docs/licenses/scipy_license.txt) |
| `src/Gaia/Numerics/SciPy.cs` (가우시안 필터) | `scipy.ndimage` 1차원 상관 필터(`NI_Correlate1D`) 및 가우시안 커널 | BSD-3-Clause, SciPy Developers | [scipy_license.txt](docs/licenses/scipy_license.txt) |
| `src/Gaia/Core/Config.cs` (`DiffLib`) | CPython 3.13 `Lib/difflib.py`의 `SequenceMatcher`, `get_close_matches` (오타 설정 키 유사 후보 안내용) | PSF License Version 2 | [python_license.txt](docs/licenses/python_license.txt) |
| `src/Gaia.Figures/Raster.cs`, `src/Gaia/Compare/CompareRender.cs` | Matplotlib 정규화(`Normalize`, `TwoSlopeNorm`) 및 음영 기복(`LightSource` hillshade·soft blend) 수식 | Matplotlib License | [matplotlib_license.txt](docs/licenses/matplotlib_license.txt) |
| `src/Gaia/Bake/ColormapData.cs`, `src/Gaia.Figures/FigureColormapData.cs` | Matplotlib 3.11.2 색상표 조회 배열 (색상표별 세부 라이선스는 아래 표 참고) | 아래 표 참고 | 아래 표 참고 |

**주요 라이선스 준수 사항:**
- **BSD-3-Clause:** 원저작권 문구, 3개 조항, 면책 조항을 보존하며 원작자 이름을 허가 없이 홍보에 사용하지 않습니다.
- **PSF-2.0 및 Matplotlib 라이선스:** 원저작권 문구를 보존하고 원본 대비 변경 사항을 요약해 밝힙니다.

**색상표별 출처와 라이선스** (`GaiaOcean`, `GaiaLand`는 이 저장소에서 자체 정의한 색상표이므로 MIT 적용):

| 색상표 이름 | 사용 위치 | 원작자 / 출처 | 라이선스 | 라이선스 원문 |
|---|---|---|---|---|
| `viridis`, `magma` | 두 파일 모두 (`magma`는 `FigureColormapData.cs` 전용) | Nathaniel J. Smith, Stéfan van der Walt, Eric Firing | CC0 1.0 (퍼블릭 도메인 기증) | — |
| `Blues`, `YlGnBu` | 두 파일 모두 (`Blues`는 `FigureColormapData.cs` 및 `Terrain` 하위 128색에 사용) | Cynthia Brewer, Mark Harrower, Penn State Univ. (ColorBrewer) | Apache-2.0 | [matplotlib_license_colorbrewer.txt](docs/licenses/matplotlib_license_colorbrewer.txt), [apache_license_2.0.txt](docs/licenses/apache_license_2.0.txt) |
| `gist_earth` | `FigureColormapData.cs` (`Terrain` 상위 128색 포함) | David H. Munro (Yorick · Gist), Univ. of California | Yorick License (BSD 유사 허용형) | [matplotlib_license_yorick.txt](docs/licenses/matplotlib_license_yorick.txt) |
| `copper`, `tab20` | `copper`는 `FigureColormapData.cs`, `tab20`은 두 파일 모두 | Matplotlib Development Team (`tab20`은 Vega `category20` 유래) | Matplotlib License | [matplotlib_license.txt](docs/licenses/matplotlib_license.txt) |

**원본 대비 변경 요약 (PSF / Matplotlib 라이선스 고지 의무):**
- **Matplotlib:** Matplotlib 3.11.2에서 추출한 룩업 테이블 수치 자체는 변경하지 않고 C# 정적 배열로 옮겼으며, 정규화 및 음영 기복 수식은 C#으로 재작성했습니다.
- **CPython `difflib`:** Python 함수를 C#으로 이식하면서, UTF-16 코드 유닛 기반인 C# 문자열을 유니코드 코드 포인트(`Rune`) 배열로 변환해 Python과 동일한 문자 단위로 비교하도록 조정했습니다.

---

## 3. 실제 지구 데이터셋에서 추출해 저장소에 커밋한 파일

아래 파일들은 자체 저작물이 아니므로 원자료의 이용 조건과 출처 표기 의무를 따릅니다. 원자료 전체 다운로드 및 상세 주의사항은 [data/README.md](data/README.md)에 있습니다.

| 저장소 경로 | 원자료 출처 | 이용 조건 | 인용 문헌 |
|---|---|---|---|
| `tests/fixtures/lope_tile512_30m.npz`, `tests/fixtures/rabi_tile512_30m.npz` | NASA AfriSAR(가봉 열대우림 항공 레이더 자료) 내 SRTM 기반 지형 고도 타일 | NASA 공개 과학 데이터 (이용 제한 없음, 학술 인용 권장) | Hawkins 외 2018, `doi:10.3334/ORNLDAAC/1577` |
| `analysis/afrisar/results/*.npz`, `analysis/veg/results/lope_exemplar_profiles.npz`, `docs/figures/afrisar_overview.png` | AfriSAR 원자료로부터 산출한 요약 통계와 그림 | 위와 같음 | 위와 같음 |
| `configs/pilot_basins.csv` | OCTOPUS v2($^{10}\text{Be}$ 유역 침식률 데이터베이스)에서 추출한 파일럿 유역 40개 메타데이터 | 라이선스 표기 혼재로 보수적으로 **CC BY-NC-SA 4.0**(출처 표시·비상업·동일조건변경허락) 적용 | Codilean 외 2022, `doi:10.5194/essd-14-3695-2022` |
| `configs/reference/earth.json` | ETOPO 2022, CHELSA, Global Aridity v3.1, RiverATLAS v1.0, Copernicus GLO-90, OCTOPUS v2, AfriSAR에서 집계한 분포·곡선 요약표(43 kB) | 각 원자료의 출처 표기 및 비상업 조건(Copernicus 고지문, OCTOPUS CC BY-NC-SA 4.0, Global Aridity 비상업 조건 등) 준수 ([configs/reference/README.md](configs/reference/README.md)) | 파일 내 `sources` 필드 및 [data/README.md](data/README.md) |
| `docs/licenses/copernicus_dem_licence_cdse_2025-02-21.pdf`, `docs/licenses/*.txt` | Copernicus DEM 및 오픈소스 라이선스 원문 문서 | 각 발행 기관의 원문 저작물(참고 및 고지용 보관) | — |

---

## 4. 설치해서 사용하는 외부 패키지 의존성

아래 패키지들은 저장소에 포함되지 않고 각 개발 환경에서 설치 시 내려받습니다(정확한 버전은 `packages.lock.json` 및 `uv.lock` 참고).

| 사용 영역 | 패키지 | 라이선스 |
|---|---|---|
| 생성기 핵심 `src/Gaia` | 외부 NuGet 패키지 없음 | — |
| 결과 그림 `src/Gaia.Figures` (`Gaia.Cli`, `Gaia.Tests`에서 참조) | `ScottPlot`, `SkiaSharp`, `HarfBuzzSharp`, `PureHDF` | MIT |
| Godot 뷰어 `engine/` | `GodotSharp`, `GodotSharpEditor`, `Godot.SourceGenerators` | MIT |
| C# 테스트 `tests/Gaia.Tests` | `xunit.v3` 및 하위 패키지 / `Microsoft.Testing.Platform` 등 | Apache-2.0 / MIT |
| 커널 벤치마크 `tools/ComputeBench` | `ILGPU` 1.5.3 | University of Illinois/NCSA (MIT 유사 허용형) |
| Python 기본 의존성 (`gaia_studio` 실행용) | `numpy`, `scipy` | BSD-3-Clause |
| Python `dev` 그룹 | `pytest`, `ruff`, `pillow` / `hypothesis` / `matplotlib` | MIT·HPND / MPL-2.0 / Matplotlib License |
| Python `data` 그룹 (`gaia earth-ref` 등 원자료 읽기용) | `h5py`, `h5netcdf`, `rasterio`, `geopandas` / `xarray`, `pyarrow` / `pyogrio` | BSD / Apache-2.0 / MIT |
| Python `analysis` 그룹 | `pyflwdir`, `landlab` / `numba`, `h5py` | MIT / BSD |
| Python `gpl` 그룹 (`analysis/` 전용) | `fastscapelib`, `topotoolbox` | GPL-3.0 (`analysis/` 외부 import 금지) |
| Python `notebook` 그룹 | `jupyterlab`, `ipykernel` | BSD-3-Clause |

**실행 바이너리 배포 시 유의사항:** Godot 내보내기 앱(`.app`, `.exe`)이나 `dotnet publish` 결과물에는 위 런타임 라이브러리와 Godot 엔진 바이너리가 함께 패키징됩니다. 바이너리를 외부에 배포할 때는 포함된 패키지와 Godot 엔진의 제3자 라이선스 고지문을 함께 동봉해야 합니다([Godot 공식 라이선스 준수 안내](https://docs.godotengine.org/en/stable/about/complying_with_licenses.html)).

---

## 더 볼 곳

- 외부 코드·데이터 도입 및 라이선스 격리 규칙: [docs/conventions.md](docs/conventions.md) 9절
- 지구 원자료별 의무 출처 표기 문구: [data/README.md](data/README.md)
- 지구 비교 기준 요약 파일 안내: [configs/reference/README.md](configs/reference/README.md)
- 테스트 픽스처 재생성 방법: [tests/fixtures/README.md](tests/fixtures/README.md)
