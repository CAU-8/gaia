# docs/design/research — 초기 설계 조사 원본

설계도([docs/design/blueprint.md](../blueprint.md))에 인용된 선행 연구 비교표, 전 지구 DEM 용량, 파일럿 분석 수치의 출처를 추적할 때 참고하는 폴더입니다. 2026-10-01 초기 설계 조사 세션에서 생성된 JSON 기록을 원형 그대로 보관하고 있으며, 이후 설계 변경 사항과 차이가 있을 때는 항상 `blueprint.md`와 `docs/pipeline.md`를 우선합니다.

| 파일 | 초기 파일명 | 담긴 내용 |
|---|---|---|
| `prior_art_research.json` | `research.json` | 학술 지형 생성 논문, 행성 생성기, 수문·침식 시뮬레이션 도구 선행 조사 |
| `prior_art_verify.json` | `verify.json` | 위 선행 조사에 대한 원문 대조 및 수치·주장 교차 검증 기록 |
| `roadmap_synthesis.json` | `roadmap.json` | 프로젝트 범위·일정·위험 요소 종합안 및 스케일별 잠재 결함 정리 |
| `global_dem_catalog.json` | `global_dem.json` | 전 지구 DEM(GLO-30/90, GEDTM30, FABDEM 등) 용량, 라이선스, 다운로드 경로 |
| `afrisar_usage.json` | `afrisar_usage.json` | NASA AfriSAR(ORNL 1577) 레이더 자료 활용 가능성 및 초기 파일럿 분석 결과 |

## JSON 내 경로 치환 표기

개인 로컬 환경 경로가 노출되지 않도록 JSON 내부의 파일 경로 문자열만 아래 플레이스홀더로 치환해 두었습니다(데이터 구조와 수치는 원본 그대로 유지).

| 표기 | 의미 |
|---|---|
| `<scratchpad>` | 초기 조사 세션에서 사용한 임시 작업 폴더 (현재 삭제됨) |
| `<repo>` | 이 저장소 루트 경로 |
| `<vault>` | 초기 설계 가이드(`planet_guide.md`) 원본이 있던 로컬 문서 보관소 |

임시 작업 폴더에 있던 분석 스크립트와 산출물 가운데 재현에 필요한 파일은 저장소 내 정식 경로로 이전했습니다.

| 초기 임시 경로 (`<scratchpad>/…`) | 현재 저장소 경로 |
|---|---|
| `afrisar/geocode.py`, `hydro.py`, `chi.py`, `eco.py` | `analysis/afrisar/` 내 동일 파일명 |
| `afrisar/tomo.py`, `ground.py`, `fig.py`, `ch4_stats.py` | `analysis/afrisar/profile_stats.py`, `ground_canopy.py`, `fig_overview.py`, `ch4_reference.py` |
| `ztest/inzip2.py` | `analysis/afrisar/bench_inzip_read.py` |
| `veg/pilot_lope.py`, `diag_lope.py`, `pilot2_lope.py`, `pilot3.py`, `exemplars.py` | `analysis/veg/pilot_lope.py`, `diag_range_artifact.py`, `pilot2_detrended.py`, `pilot3_fourier.py`, `exemplars.py` |
| `s3_list.py`, `verify_demcat/s3sum.py`, `otsum.py`, `cmr.py`, `mydem/bench/bench.py` | `analysis/dem_catalog/s3_list.py`, `s3_prefix_sum.py`, `opentopo_sum.py`, `cmr_granules.py`, `bench_flow.py` |
| `scale.py`, `checks.py` | `analysis/scale/scale_ladder_calcs.py`, `process_checks.py` |
| `wheels.py` (+ `wheels2.py`) | `tools/check_wheels.py` |
| `afrisar/out/*.npz`, `veg/*.npz` | 대용량 중간 파일은 `data/derived/`(Git 제외), 1 MB 미만 핵심 요약본만 `analysis/*/results/`에 커밋 |
| `afrisar/out/lopeTomoDTM_*` | `data/derived/afrisar/lope_tomo_dtm_*` |
| `afrisar/out/afrisar_overview.png`, `scale_ladder.png` | `docs/figures/` |
| `copdem_license.pdf` | `docs/licenses/copernicus_dem_licence_cdse_2025-02-21.pdf` |

일회성 보조 스크립트(`demcat_agent/s3par.py`, `otlist.py`, `mydem/s3list_my.py`, `veg/pdftxt.py` 등)는 저장소에 포함하지 않았습니다.
