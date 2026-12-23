# 용어집

> Gaia의 문서, 설정, 스튜디오, Godot 엔진 화면에 등장하는 주요 용어를 정리했습니다. 새로 합류한 팀원이 별도 검색 없이 바로 이해할 수 있도록 한 줄 뜻과 코드·설정 식별자, 화면에서 확인하는 위치를 함께 적었습니다. 별도 표기가 없는 수치는 노트북 기본 설정(`laptop` 프로필, 지구 크기 행성) 기준입니다.

---

## 1. 전체 구조와 실행 단위

| 용어 | 코드·설정 식별자 | 뜻 | 확인 위치 / 관련 문서 |
|---|---|---|---|
| 행성 | `planet` | 생성기가 통째로 만드는 구면 천체. 기본값은 지구 크기(`earth`, 반지름 6,371 km)이며, `--planet mars`(화성 크기, 반지름 3,389.5 km)와 `--planet small10`(반지름 10 km 소행성급 천체)도 선택 가능 | 스튜디오 '행성 지도' 탭, Godot 지구본 |
| 스케일 (거시·중간·미시) | — | 같은 행성을 계산하고 표현하는 세 단계 해상도 배율. 거시는 행성 전체(`L0`, 약 19.5 km), 중간은 히어로 유역(`L2`, 25 m), 미시는 걸어 다니는 회랑(`L3`, 2 m) | [blueprint.md](design/blueprint.md) 3장 |
| 행성 지도 (L0) | `planet`, `l0_n_per_face` | 행성 전체를 큐브스피어 격자로 덮는 거시 지도. 면당 512 × 512칸(총 약 157만 칸), 한 칸 폭 약 19.5 km(서울 남북 길이의 약 3분의 2) | 스튜디오 '행성 지도' 탭 |
| 히어로 유역 (L2) | `hero` | 행성에서 고른 강 유역 하나를 25 m 격자(수영장 레인 하나 길이)로 정밀하게 다시 계산한 영역. 한 변 32 km(서울만 한 정사각형), 1280 × 1280칸 | 스튜디오 '히어로 지도' 탭 |
| 회랑 (L3) | `corridor` | 히어로 유역 안에서 플레이어가 직접 걸어 다니도록 구운 6 km × 1 km(여의도 면적의 약 2배) 3D 구역. 지표 높이맵은 2 m 간격, 땅속 암석 격자는 4 m × 4 m × 2 m | Godot 회랑 장면 (`main.tscn`) |
| 사슬 (인과 사슬) | chain | 앞 단계 계산 결과가 다음 단계의 물리적 입력이 되도록 이은 세 갈래 기능 축(뼈대·조각·내부) | [blueprint.md](design/blueprint.md) 4장 |
| 뼈대 사슬 (사슬 1) | `Planet/` | 판 → 지각 → 해양저·융기. 행성 어디에서 땅이 얼마나 솟아오르고 가라앉는지 결정 | 3절 |
| 조각 사슬 (사슬 2) | `Geology/`, `Hydro/`, `Landscape/` | 암석 + 비 → 절벽·골짜기. 융기한 땅을 강과 산비탈이 깎아 평형 지형을 형성 | 4절 |
| 내부 사슬 (사슬 3) | `Subsurface/` | 수위 → 지하수 → 동굴. 지표의 강·호수 수면과 암석 투수율로부터 지하수면과 동굴 높이를 결정 | 5절 |
| 1~4단계 | stage | 한 스케일 안에서 지형을 만드는 계산 순서. 1단계 재료(판·지각·융기·기후·지질), 2단계 솔버(산·강 평형 고도), 3단계 후처리(선상지·산사태 둑·호수 분지·기복 보정), 4단계 땅속 값(수면·토양·지하수면·동굴) | 스튜디오 '진행' 탭, [pipeline.md](pipeline.md) 1장 |
| 유역 | basin | 내린 빗물이 지형을 따라 모여 하나의 출구로 빠져나가는 땅 전체 | — |
| 히어로 자리 | `hero.site_lat_lon_deg` | 히어로 유역을 배치할 `[위도, 경도]`(단위 °). 빈 목록(`[]`)이면 생성기가 융기 기울기·석회암·기복 점수로 자동 선정하며, 바다·내륙 닫힌 분지·위도 55° 바깥·해안 인접 좌표를 지정하면 가장 가까운 유효 후보를 안내하고 중단 | 스튜디오 '히어로 자리', `gaia hero --from <행성> --set` |
| 평면 히어로 | `--flat`, `Flat.FlatHero` | 행성 전체를 만들지 않고, 고정된 가상 융기·출구 경계조건으로 유역 하나만 빠르게 생성하는 모드. `gaia all`에서는 행성에 유효한 히어로 후보지가 전혀 없을 때만 이 모드로 대체(`NoHeroSiteException`) | `gaia hero --flat`, 스튜디오 체크박스 |
| 본류와 지류 | `Corridor.MainStem` | 유역에서 가장 큰 중심 강줄기(본류)와 본류로 합류하는 작은 강줄기(지류). 회랑 후보지는 본류와 주요 지류를 따라 탐색 | 회랑 생성 로그 |
| 지구본 | `globe` | 행성 전체를 3D 구체로 돌려 보며 고도·판·기후·암석·바이옴 레이어를 확인하는 Godot 장면(면당 256 × 256 격자) | Godot 지구본 장면 (`M` 키), [engine/GLOBE.md](../engine/GLOBE.md) |
| 묶음 (번들) | `Bundle` | 각 생성 단계(`planet/`, `hero/`)가 디스크에 저장하는 결과 폴더. 매니페스트(`manifest.json`), 격자 그래프(`graph.npz`), 필드별 배열(`.npy`)로 구성 | `out/<실행명>/planet`, `hero` |
| 실행 폴더 | `--out`, `RunFolder` | 한 번의 실행에서 생성된 `planet/`, `hero/`, `corridor/`, `globe/`가 함께 저장되는 상위 폴더. 상위 단계를 다시 실행하면 이전 하위 단계 폴더를 자동으로 정리해 서로 다른 실행 결과가 섞이지 않게 보장 | `out/<이름>`, [pipeline.md](pipeline.md) 11장 |
| 설정 해시 | `config_digest`, `Config.Digest` | 설정값으로 계산한 12자리 SHA-256 해시. 결과에 영향을 주지 않는 스레드 수(`profile.compute.numba_threads`)는 제외하고 계산 | `manifest.json`, 스튜디오 '개요' 탭 |
| 상위 묶음 표지 | `parent`, `hero_bundle`, `RunFolder.BundleId` | 하위 단계 결과를 만들 때 입력으로 사용한 상위 묶음의 식별 정보(종류, 설정 해시, 시드). 단계 간 일치 여부 검증에 사용 | `manifest.json`, [pipeline.md](pipeline.md) 11장 |
| 프로필 | `profile` (`tiny`, `laptop`, `lab`) | 격자 크기와 해상도를 묶어 둔 프리셋. `tiny`는 수 초 내 테스트용, `laptop`은 노트북 기본용(약 1분), `lab`은 고해상도 워크스테이션용 | `--profile`, `configs/profiles/` |
| 시드 | `planet.seed`, `--seed` | 결정론적 해시 난수의 출발 번호. 같은 운영체제와 CPU 아키텍처에서는 스레드 수와 무관하게 바이트 단위로 동일한 행성을 재현 | 스튜디오 왼쪽 패널, `--seed` |
| 설정 덮어쓰기 | `--set 키=값` | TOML 설정 파일을 직접 수정하지 않고 실행 시 특정 매개변수만 바꿔 적용하는 옵션 | CLI `--set`, 스튜디오 왼쪽 패널 |

---

## 2. 격자와 공간 표현

| 용어 | 코드·설정 식별자 | 뜻 | 확인 위치 / 관련 문서 |
|---|---|---|---|
| 칸 (셀) | cell | 지도를 나누는 기본 격자 단위. 각 필드는 칸마다 값 하나를 가짐 | — |
| 큐브스피어 | `Cubesphere` | 정육면체 여섯 면을 각각 $n \times n$ 격자로 나눈 뒤 탄젠트 투영으로 구면에 펼친 격자. 위경도 격자와 달리 극지방에서 칸이 좁아지거나 쏠리지 않음 | [pipeline.md](pipeline.md) 3장 |
| 면 | face (`0`~`5`) | 큐브스피어를 이루는 여섯 면 가운데 하나 | — |
| 거친 격자 | `coarse_n_per_face` | 판 운동과 지각 두께처럼 완만하게 변하는 거시 재료를 먼저 계산하는 저해상도 구면 격자(`laptop` 기준 면당 128 × 128칸, 한 칸 약 78 km) | `Planet/Materials.cs` |
| 칸 그래프 | `CellGraph` | 각 칸의 좌표(`Pos`), 8방향 이웃 번호(`Nbr`), 이웃까지의 거리(`Dist`), 면적(`Area`)을 담은 공통 자료구조. 구면 행성과 평면 유역이 동일한 솔버·수문 코드를 공유하게 해 줌 | `Core/Graph.cs`, [pipeline.md](pipeline.md) 2장 |
| 필드 | `Fields` | 칸마다 값 하나씩 저장되는 데이터 레이어(예: 고도 `z_m`, 유량 `discharge_m3_per_yr`). 등록된 이름·단위·자료형만 사용 | `Core/Fields.cs`, 스튜디오 지도 목록 |
| 노드 흔들기 | `landscape.jitter` | 강이 바둑판의 가로·세로·45° 줄을 따라 인위적으로 뻗지 않도록 각 칸의 계산점을 격자 중심에서 최대 반 칸씩 무작위로 옮기는 처리 | `Core/Graph.cs` |
| 대표점 | `CellGraph.Pos` | 노드 흔들기로 옮겨진 실제 물리 계산 위치. 솔버 고도와 `L0` 필드는 칸 정중앙이 아니라 이 대표점에서 계산됨 | [pipeline.md](pipeline.md) 3장 |
| 대표점 보간 | `NodeStencil`, `SphereDelaunay` | 구면 대표점들을 들로네 삼각분할(외접원 안에 다른 점이 없도록 고른 삼각형망을 만드는 기법)로 잇고, 연속 필드는 삼각형 세 꼭짓점 가중 보간으로, 범주 필드는 최근접 대표점으로 읽어 오는 방식. 히어로 유역이 `L0` 값을 매끄럽게 물려받을 때 사용 | `Core/NodeStencil.cs`, [pipeline.md](pipeline.md) 3장 |
| 격자 정렬 지수 | `grid_alignment` | 강줄기가 바둑판 격자 축(가로·세로·대각선)을 얼마나 편드는지 재는 지표. 각 강 칸에서 6칸 하류까지의 방향이 격자 축에 놓이는 비율을 무작위 흐름 기대치로 나눈 값(1.0이면 편향 없음, 합격 기준 1.3 미만, 유효 강 칸 250개 미만이면 판정 생략) | 점수표, `Metrics/Drainage.cs` |

---

## 3. 뼈대 사슬: 판, 지각, 융기, 기후, 해양

| 용어 | 코드·설정 식별자 | 뜻 | 확인 위치 / 관련 문서 |
|---|---|---|---|
| 판 (지각판) | `plate_id` | 행성 표면을 이루는 암석권 조각들. 각기 다른 회전축과 속도로 연간 수 cm씩 이동 | 스튜디오 '판' 지도 |
| 판 경계 (수렴·발산·변환) | `boundary_type` | 두 판이 부딪히는 수렴 경계(산맥·해구), 벌어지는 발산 경계(해령·대륙 열곡), 어긋나 스치는 변환 경계 | 스튜디오 판 경계 오버레이 |
| 섭입과 충돌 | subduction, collision | 무거운 해양판이 다른 판 밑으로 파고드는 현상(섭입)과 두 대륙판이 정면으로 부딪혀 지각이 두꺼워지는 현상(충돌, 예: 히말라야) | `Planet/Uplift.cs` |
| 대륙 열곡 | `uplift.rift_subsidence_m_per_yr`, `dist_divergent_m` | 대륙 안에서 판이 갈라지는 발산 경계를 따라 땅이 꺼지는 골짜기(경계선 양쪽 50 km 이내 대륙이 침강) | 스튜디오 융기 지도(음수 영역), [pipeline.md](pipeline.md) 4.4절 |
| 지각과 지각평형 | `Crust` | 판 상부의 암석층(대륙 약 35 km, 해양 약 7 km)과, 물에 뜬 얼음처럼 두꺼운 지각일수록 맨틀 위에 더 높이 뜬다는 원리(Airy 지각평형) | `Planet/Crust.cs` |
| 해양저 나이 | `ocean_age_myr` | 해령에서 새 해양 지각이 만들어진 뒤 흐른 시간(Myr). 오래될수록 식고 무거워져 수심이 깊어짐 | 스튜디오 해양 지도 |
| 해수면 | sea level | 지정한 바닷물 총부피(`ocean.water_volume_m3`)를 가장 낮은 해저부터 채워 결정한 수면 높이(작은 행성 `small10`은 목표 바다 면적 비율로 결정) | `Planet/Ocean.cs` |
| 융기 속도 ($U$) | `uplift_m_per_yr` | 땅이 솟아오르는 속도($\text{m/yr}$). $1\text{ mm/yr}$는 1,000년에 1 m 상승 | 스튜디오 융기 지도 |
| 지각 세기 한계 | `uplift.elevation_limit_m` | 산맥이 무한정 높아지지 않도록, 1차 솔버 풀이의 평균 고도가 한계치(기본 5,500 m, 백두산의 약 2배)에 가까울수록 융기 속도를 감쇠해 다시 푸는 규칙 | `Pipeline.StrengthLimitedUplift` |
| 판이 준 원래 융기 | `uplift_tectonic_m_per_yr` | 지각 세기 한계로 감쇠하기 전의 순수 판 구조 융기 속도. 지층 습곡 진폭은 이 값으로 정하고, 지형 솔버는 감쇠된 `uplift_m_per_yr`를 사용 | 스튜디오 지질·융기 지도 |
| 깎인 두께 (노출 깊이) | `exhumation_m` | 산맥이 솟는 동안 깎여 나간 누적 암석 두께. 값이 클수록 깊은 지하에서 변성된 암석이 지표에 드러남 | 스튜디오 지질 지도 |
| 기후 (강수·기온·유출) | `precip_m_per_yr`, `temperature_c`, `runoff_m_per_yr` | 위도, 고도, 바람이 바다에서 실어 온 물기로 계산한 연강수량과 연평균 기온, 그리고 강수량에서 증발산량을 빼 실제로 강으로 흘러드는 물의 양(유출) | `Planet/Climate.cs`, 스튜디오 기후 지도 |
| 건조 지수 | $\text{AI} = P / \text{PET}$ | 연강수량($P$)을 잠재 증발산량($\text{PET}$, 수분이 충분할 때 증발 가능한 최대량)으로 나눈 값. 0.5 미만은 건조·반건조 기후대 | [pipeline.md](pipeline.md) 4.6절 |
| 바람이 실어 온 물기 | `[moisture]`, `Moisture.Compute` | 바람이 바다 위에서 채우고 땅과 산을 지나며 잃는 물기(0~1). 비에 곱함. 작으면 사막이 됨. 위도 27.5° 둘레에는 여름비를 더함 | 스튜디오 강수 지도, [pipeline.md](pipeline.md) 4.5절 |
| 닫힌 분지 | `[inland_basins]`, `InlandBasins` | 강물이 바다에 닿지 못하고 증발해 사라지는 내륙의 땅. 카스피해 둘레와 사하라가 그렇습니다. 지구 육지의 약 5분의 1입니다 | 스튜디오 물길·호수 지도, [pipeline.md](pipeline.md) 7.9절 |
| 바이옴 | `biome` | 기온과 건조 지수로 분류한 육상 생태계 9종(빙원·툰드라·북방림·온대 활엽수림·초원·관목지·사막·사바나·열대우림)과 바다(`0`) | `Planet/Biomes.cs`, 스튜디오·지구본 '바이옴' 레이어 |
| 광상 가능성 (원래 광맥·사금) | `prospect_lode`, `prospect_placer` | 섭입대 화산호를 따라 구리·금이 생성될 가능성(`prospect_lode`, 0~1)과, 상류 광맥에서 깎여 나온 금 입자가 하류 완경사 구간에 퇴적될 사금 가능성(`prospect_placer`, 0~1) | 스튜디오 지질 지도, [pipeline.md](pipeline.md) 4.7절 |
| 해양·해안 환경 필드 | `sea_temp_c`, `sea_ice`, `river_plume`, `wave_exposure`, `seabed`, `coast_kind` | 게임 생태계 배치 등에 활용할 수 있도록 행성 묶음에 계산해 두는 6종의 해양·해안 지표: 해수면 수온(`sea_temp_c`), 해빙 여부(`sea_ice`), 하구 탁수 확산(`river_plume`), 16방향 개방도 기반 파랑 노출도(`wave_exposure`), 해저 퇴적물 종류(`seabed`: 펄·모래·자갈·암반·석회 모래), 해안 지형 종류(`coast_kind`: 모래 해변·자갈 해변·암석 해안·갯벌·백사장) | `Planet/SeaFields.cs`, 스튜디오 '해양' 그룹, [pipeline.md](pipeline.md) 4.8절 |
| 해안의 모양 | `[coast]`, `CoastForms`, `coast_form` | 해안 칸이 절벽, 낮은 해안, 물에 잠긴 골짜기, 피오르, 삼각주 가운데 무엇인지 적은 값. 피오르는 빙하가 판 골짜기에 바닷물이 들어찬 만이고, 삼각주는 강이 실어 온 흙이 어귀에 쌓인 땅 | 스튜디오 '해안의 모양' 지도, [pipeline.md](pipeline.md) 4.8절 |

---

## 4. 조각 사슬: 암석, 물길, 정상상태 솔버

| 용어 | 코드·설정 식별자 | 뜻 | 확인 위치 / 관련 문서 |
|---|---|---|---|
| 암석 물성표 | `Geology/Rocks.cs` | 암석 12종(충적층·사암·셰일·석회암·화강암·화산암·점판암·편암·편마암·대리암·규암·흙)의 침식 계수 배율($K$), 임계 경사($S_{\text{crit}}$), 투수율($\log_{10} k$), 용해성 여부 | [pipeline.md](pipeline.md) 5.1절 |
| 용암이 덮은 땅 (용암 대지) | `[lava_fields]`, `lava_thickness_m`, `lava_base_m` | 용암이 넓게 흘러 굳은 땅. 용암이 한꺼번에 쏟아진 용암 대지, 화산호, 열곡, 판 안쪽의 용암 벌판 네 곳에 둠 | 스튜디오 용암층 두께 지도, [pipeline.md](pipeline.md) 5.4절 |
| 순상지·대지·분지 | `[sediment_cover]`, `basement_top_m` | 대륙 안쪽을 퇴적층의 두께로 나눈 세 가지 땅. 순상지는 화강암과 편마암이 드러난 땅, 대지는 3 km 이하의 퇴적층이 덮은 땅, 분지는 3~8 km가 쌓인 땅입니다 | 스튜디오 '기반암 꼭대기 높이'와 지표 암석 지도, [pipeline.md](pipeline.md) 5.3절 |
| 골짜기 바닥 | `[valley_floor]`, `ValleyFloor` | 강이 굽이치며 옆으로 깎아 만든 강가의 평평한 땅. 큰 강일수록 넓습니다 | 히어로 유역 지형, [pipeline.md](pipeline.md) 7.8절 |
| 지질 템플릿과 지질 기둥 | `template_id`, `strata_bottom_m`, `strata_rock` | 판 경계 거리에 따라 배정되는 3종의 층서 구조(탄산염 탁상지, 습곡충상대, 기반암+화산호)와 각 칸의 깊이별 암석 층 기둥 | `Geology/Model.cs`, Godot 지층 단면 |
| 변성과 용해성 암석 | metamorphism, `Rocks.Soluble` | 깊은 매몰 온도에 의해 암석이 변하는 현상(셰일→점판암→편암→편마암, 석회암→대리암, 사암→규암)과 물에 녹아 동굴을 만드는 탄산염암(석회암·대리암) | `Geology/Rocks.cs` |
| 웅덩이 메우기 | `Depressions.FillDepressions` | Priority-Flood 알고리즘으로 내륙 웅덩이를 채워 모든 육지 칸에서 바다(또는 유역 출구)까지 끊김 없는 내리막 경로를 확보하는 처리 | `Hydro/Depressions.cs` |
| D8 라우팅과 수신 칸 | `Routing.D8Receivers`, `receiver` | 각 칸에서 가장 가파른 내리막 이웃 하나를 물이 흘러갈 수신 칸(`receiver`)으로 선택하는 물길 결정 방식 | `Hydro/Routing.cs` |
| 히스테리시스와 고정 칸 | `hysteresis_eta`, `n_frozen` | 솔버 반복 중 물길 진동을 막기 위해 새 방향이 기존보다 2% 초과해 가파를 때만 방향을 바꾸고(히스테리시스), 16회 이상 뒤집힌 칸은 역류가 생기지 않는 한 방향을 묶어 두는(고정 칸) 안정화 장치 | `Landscape/Solver.cs` |
| 비탈의 상류 넓이 | `hillslope_area_m2`, `Solver.LawDischarge` | 비탈에서 낮은 이웃 모두에게 나눠 보내며 모은 상류 넓이. 비탈의 경사를 정하는 데만 쓰고, 강물은 이웃 한 칸으로만 보냄 | 스튜디오 히어로 지도, [pipeline.md](pipeline.md) 7.1절 |
| 상류 면적·유량·퇴적물 유량 | `drainage_area_m2`, `discharge_m3_per_yr`, `sediment_flux_m3_per_yr` | 해당 칸으로 빗물을 모아 주는 상류 집수 면적($A$, $\text{m}^2$), 연간 통과 수량($Q$, $\text{m}^3/\text{yr}$), 연간 통과 토사 부피($Q_s$, $\text{m}^3/\text{yr}$) | `Hydro/Accumulate.cs`, 스튜디오 물 지도 |
| 오목도 ($\theta$)와 강 가파름 ($k_s$) | `landscape.theta`, `k_s` | 하류로 갈수록 강 경사가 완만해지는 지수($\theta = 0.45$)와 동일 유량에서의 하천 가파름 계수($S_r = k_s Q^{-\theta}$) | `Landscape/Solver.cs` |
| 임계 경사 ($S_{\text{crit}}$)와 사면 확산 | `s_crit`, `hillslope_diffusivity_m2_per_yr` | 산비탈이 무너지지 않고 버티는 최대 경사($S_{\text{crit}}$)와 토양이 천천히 흘러내려 능선 꼭대기를 둥글게 다듬는 확산 과정 | `Landscape/Solver.cs` |
| 정상상태 솔버 | `Solver.SolveSteadyState` | 융기 속도와 침식 속도가 평형을 이룬 지형을 구하는 핵심 계산기. 물길 결정과 상류 방향 층별 적분을 수렴 조건(방향 변화 0, 고도 변화 < 0.1 m)까지 반복 | 로그 `[2단계] 솔버`, [pipeline.md](pipeline.md) 7.1절 |
| 반복 상한 | `max_flow_iterations` | 수렴하지 않는 시드에서도 계산을 종료하는 최대 반복 횟수(`L0` 400회, `laptop` 히어로 800회) | 스튜디오 경고 배너, 점수표 `solver_converged` |
| 층 경계별 적분 | `Solver.IntegrateCell` | 하류 칸에서 상류 칸으로 높이를 쌓을 때 지층 경계면을 지날 때마다 해당 암석의 평형 경사로 전환해 단단한 암석층에 절벽을 형성하는 적분법 | `Landscape/Solver.cs` |
| 거친 격자 먼저 풀기 / 미리 풀기 | `Warmstart`, `Flat.PresolveSurface` | 히어로 유역 수렴을 앞당기기 위해 4배 거친 격자에서 초기 지형을 먼저 구하는 단계(`Warmstart`), 그리고 평면 히어로에서 지층 깎임 두께를 정하기 위해 거친 격자를 먼저 한 번 푸는 단계(`PresolveSurface`) | `Landscape/Warmstart.cs`, `Hero/Flat.cs` |
| 선상지 | `Fans.AddFans`, `fan` | 산지에서 평야로 나와 강 경사가 급감하는 지점에 부채꼴 퇴적 원뿔을 얹는 3단계 후처리(`not_steady` 표시) | `Landscape/Fans.cs`, 스튜디오 오버레이 |
| 산사태 둑과 메운 평지 | `Dams.Apply`, `FillAlluvial`, `dam` | 히어로 유역의 가파른 골짜기에서 암석 붕괴로 형성되는 자연 둑과 그 상류에 토사가 쌓여 만들어진 완만한 충적 평지. 토사가 아직 다 메우지 못한 젊은 둑 상류에만 산지 호수가 남음 | `Landscape/Dams.cs`, [pipeline.md](pipeline.md) 7.4절 |
| 호수 분지와 빙하 침식 흔적 | `Hollows.AddBasins`, `glaciated` | 행성 지도(`L0`)에서 호수가 생길 우묵한 지형을 만드는 후처리. 퇴적이 따라가지 못하는 침강 열곡대와, 빙하기·현재 빙하 분포(`Glaciation.IceCover`)에 따라 얼음이 깎아 낸 고위도 지대에 분지를 형성하고 깊이 2 m 미만·면적 1 ha 미만의 얕은 웅덩이는 메움 | `Landscape/Hollows.cs`, `Planet/Glaciation.cs` |
| 빙하 골짜기와 권곡 | `[glacial_valleys]`, `GlacialValleys.Apply` | 빙하가 U자로 넓힌 골짜기와, 뒤에 높은 비탈이 있는 골짜기 머리에 판 둥근 우묵한 자리(권곡). 물이 고이면 산의 호수가 됨 | 추운 산지의 히어로 유역, [pipeline.md](pipeline.md) 7.10절 |
| 아격자 기복 보정 | `Relief.SubgridRelief`, `relief_m` | 약 19.5 km 크기인 `L0` 칸 하나 안의 골짜기 바닥(`z_m`)과 능선 사이의 높이 차를 수식으로 추정한 값. 평균 지표 고도(`z_mean_m`) 산출에 사용 | `Landscape/Relief.cs` |
| Hack 법칙 지수 | `hack_exponent` | 유역 본류 길이 $L$과 유역 넓이 $A$의 거듭제곱 관계($L = c A^h$)에서 지수 $h$(지구 하천은 보통 0.49~0.60) | 점수표, `Metrics/Drainage.cs` |

---

## 5. 내부 사슬: 수면, 토양, 지하수, 카르스트 동굴

| 용어 | 코드·설정 식별자 | 뜻 | 확인 위치 / 관련 문서 |
|---|---|---|---|
| 수면과 강·호수 판정 | `water_level_m`, `is_river`, `is_lake` | 바다·호수·강의 물 표면 고도와 유량 문턱(`0.3 m³/s`) 이상인 강 칸, 분지에 물이 고인 호수 칸 표시 | `Subsurface/Water.cs`, Godot 수면 레이어 |
| 호수 물수지와 닫힌 호수 | `LakeBalance.Solve`, `lake_closed` | 분지마다 유입 유량과 수면 증발량을 비교해, 유입이 많으면 인접 분지로 월류·합병(Fill–Spill–Merge)하고 증발이 많으면 바다로 나가지 못하는 내륙 닫힌 호수(`lake_closed`)나 마른 소금 분지(`LakeState.Dry`)로 두는 계산 | `Hydro/LakeBalance.cs`, [pipeline.md](pipeline.md) 8.1절 |
| 사라지는 개울 (복류 하천) | `KarstStreams.Apply`, `karst_exchange_m3_per_yr` | 히어로 유역의 석회암 지대에서 지하수면보다 높이 떠 있는 작은 개울이 싱크홀로 빨려 들어가 마른 골짜기를 남기고(음수), 아래층 동굴을 거쳐 큰 강가의 샘으로 다시 솟아나는(양수) 카르스트 물길 | `Subsurface/KarstStreams.cs`, [pipeline.md](pipeline.md) 8.5절 |
| 토양 두께와 맨 암반 | `soil_thickness_m`, `bare_rock`, `soil.bare_slope_ratio` | 기후 기반 최대 토양 생성률이 침식률보다 빠르고 주변 평균 경사가 암석 임계 경사의 0.9배 미만인 곳에 쌓이는 흙 두께와, 그렇지 않아 암석이 그대로 노출된 맨 암반 | `Subsurface/Soil.cs`, 스튜디오 흙 지도 |
| 충적층 | alluvium | 경사 0.02 미만의 완만한 큰 강 주변에 최대 30 m 두께로 쌓이는 모래·자갈 퇴적층 | `Subsurface/Soil.cs` |
| 지하수면과 아래층 지하수면 | `water_table_m`, `water_table_lower_m` | Dupuit 근사식으로 구한 상부 지하수면(`water_table_m`)과, 셰일 같은 난투수층($\log_{10} k \le -15$) 아래 석회암 층이 큰 강과 직접 연결되어 형성하는 하부 카르스트 지하수면(`water_table_lower_m`) | `Subsurface/Groundwater.cs`, Godot 단면 뷰 |
| 동굴 층 | `cave_level_0_m` ~ `cave_level_3_m` | 동굴이 가로로 길게 뻗은 높이. 맨 아래층은 지금 지하수면이라 물에 잠기고, 위의 세 층은 강이 파기를 쉬던 옛 강 높이에 남은 마른 통로. 층 사이는 땅이 솟는 속도 × 30만 년 | `Subsurface/Caves.cs`, Godot 동굴 레이어, [pipeline.md](pipeline.md) 8.4절 |
| 바위를 가장 세게 누르는 방향 | `stress_azimuth_deg`, `stress_regime` | 판이 밀고 당겨 바위가 가장 세게 눌리는 수평 방향. 바위의 금이 이 방향으로 벌어짐 | `Planet/Stress.cs`, 스튜디오 판·지각 지도, [pipeline.md](pipeline.md) 4.9절 |
| 바위의 금과 파쇄대 | `JointSystem`, `caves.joint_cost` | 동굴 통로가 따라가는 두 방향의 금(절리)과, 그 가운데 크게 벌어진 긴 선(파쇄대) | `Subsurface/JointSystem.cs`, [pipeline.md](pipeline.md) 8.6절 |
| 화산 (화산호·열점·열곡) | `volcano_kind`, `VolcanicCones` | 바다 판이 파고드는 곳(화산호), 맨틀의 뜨거운 자리(열점), 대륙이 갈라지는 선(열곡)에 선 산. 히어로 유역에서 땅에 얹고 나이만큼 깎음 | 스튜디오 화산 지도, [pipeline.md](pipeline.md) 4.10절·7.6절 |
| 바다의 화산 줄 (호상열도) | `[island_arcs]`, `IslandArcs` | 두 바다 판이 부딪치는 곳의 위쪽 판에 줄지어 선 화산섬. 마그마가 지각을 두껍게 해 바다 밑이 떠올라 생김. 알류샨이 예 | 스튜디오 지각 두께 지도와 고도 지도, [pipeline.md](pipeline.md) 4.11절 |
| 대륙 둘레의 얕은 바다 (대륙붕) | `[shelf]`, `Shelf`, `planet.shelf_area` | 대륙 가장자리가 바닷물 바로 아래로 평평하게 깎인 띠. 바깥 끝의 깊이가 약 85 m이고, 남은 언덕은 섬이 됨 | 스튜디오 고도 지도와 바다 수심 지도, [pipeline.md](pipeline.md) 4.12절 |
| 대륙 가르기 | `plates.breakup_myr`, `Breakup` | 판이 멀어지는 곳에서 대륙이 갈라지고 그 사이에 바다가 열리는 일. 값은 갈라지기 시작한 지 평균 몇 백만 년이 지났는지이고, 0이면 가르지 않아 대륙이 한 덩어리로 뭉침 | 스튜디오 고도 지도와 판 경계 지도, [pipeline.md](pipeline.md) 4.2절 |
| 바닷가 평야 | `shelf.plain_ratio`, `Shelf.PlainFactor` | 해안을 따라 놓인 낮고 평평한 땅. 앞바다의 얕은 바다가 넓은 해안일수록 넓음 | 스튜디오 고도 지도, [pipeline.md](pipeline.md) 4.12절 |
| 대륙 조각 | `[fragments]`, `Fragments`, `continental_fragment` | 바다가 열릴 때 대륙 가장자리에서 떨어져 나와 멀어진 땅. 두꺼우면 마다가스카르 같은 섬, 얇으면 물에 잠긴 고원 | 스튜디오 '떨어져 나간 대륙 조각' 지도, [pipeline.md](pipeline.md) 4.13절 |
| 큰 강 앞바다 메우기 | `[river_shelf]`, `RiverShelf`, `sea_fill_m` | 강이 실어 온 토사의 양만큼 하구 앞바다를 메워 얕은 바다를 넓히는 일 | 스튜디오 '토사가 메운 높이' 지도, [pipeline.md](pipeline.md) 7.7절 |
| 칸보다 작은 화산섬 | `islet_count`, `islet_area_m2`, `islet_peak_m` | 행성 지도의 한 칸(약 320 km²)에 담기지 않아 개수·넓이·높이만 적어 둔 화산섬. 칸 자체는 바다로 남음 | 스튜디오 행성 지도의 주황색 칸, Godot 지구본 `I` 키, [pipeline.md](pipeline.md) 4.11절 |
| 용암 동굴과 천창 | `LavaTube`, `HeroVolume.LavaTubeM` | 용암의 겉이 굳고 속이 흘러 나가 남은 얕은 굴과, 천장이 무너져 하늘이 보이는 구멍 | `caves.glb`, [pipeline.md](pipeline.md) 7.6절 |
| 틈 동굴 | `Fissures`, `[fissures]` | 판이 당기거나 산비탈이 밀려나 바위가 벌어진 좁고 깊은 틈. 석회암이 아닌 단단한 바위에도 생김 | `caves.glb`, [pipeline.md](pipeline.md) 8.7절 |
| 큰 방 | `CaveRoom`, `[cave_shape]` | 통로가 만나거나 파쇄대가 엇갈리는 자리에서 천장이 무너져 넓어진 곳. 폭 12~120 m | `caves.glb`, [pipeline.md](pipeline.md) 8.8절 |
| 싱크홀, 수직굴, 샘, 동굴 입구 | `Sinks`, `SegIsShaft`, `BankSprings`, `cave_entrance`, `WalkInCells` | 지표수가 땅속으로 유입되는 구멍(싱크홀)과 동굴 층까지 수직으로 내려가는 굴(수직굴), 그리고 지하수가 골짜기 벽이나 강가로 빠져나오는 출구(샘·동굴 입구) | `Subsurface/CaveNetwork.cs`, Godot `T` 키 |
| 돌리네 (꺼진 땅) | `HeroVolume.DolineDepthAt` | 완만한 경사(약 12° 이하)에 놓인 싱크홀 주변 지표가 반지름 15~60 m의 그릇 모양으로 오목하게 내려앉은 카르스트 지형 | `Volume/Sample.cs`, Godot 회랑 지표 |
| 흩어진 꺼진 땅 | `DolineField`, `caves.doline_field_per_km2` | 물이 모이는 구멍이 없어도 완만한 석회암에 빗물이 스며 생긴 그릇 모양의 자리. 지름 평균 약 83 m | Godot 회랑 지표, [pipeline.md](pipeline.md) 10장 |
| 빙하가 쌓은 둑 (빙퇴석) | `[moraines]`, `Moraines` | 빙하가 싣고 온 바위 부스러기를 녹는 자리에 내려놓아 생긴 긴 둑. 골짜기를 활 모양으로 가로지르거나 벽을 따라감 | 히어로 유역 고도 지도, [pipeline.md](pipeline.md) 7.10절 |
| 동굴 통로망과 동굴 호수 | `CaveNetwork`, `Caves.SolubleFloor` | 유입량이 큰 싱크홀부터 샘까지 합류하며 굵어지는 나뭇가지 모양의 3D 동굴 통로망. 아래층 통로는 기울어진 층리면을 따라 지하수면 아래로 오르내리며(용해성 암석 바닥 `SolubleFloor` 위까지만 하강), 물이 깊게 고인 구간에 동굴 호수를 형성 | `Subsurface/CaveNetwork.cs`, `caves.glb` |

---

## 6. 굽기(베이킹)와 Godot 3D 엔진

| 용어 | 코드·설정 식별자 | 뜻 | 확인 위치 / 관련 문서 |
|---|---|---|---|
| 3D 샘플 함수 | `HeroVolume` (`Volume/Sample.cs`) | 회랑 안 임의의 3D 좌표 $(x, y, z)$에 대해 암석 종류, 수체 여부, 지표면까지의 거리, 동굴 벽까지의 거리를 계산해 주는 볼륨 질의 객체 | [pipeline.md](pipeline.md) 10장 |
| 칸 중심 재배치 | `NodeResample.SurfaceToCellCenters` | 흔들린 대표점에서 계산된 지표·지하수면·지층 바닥 높이를 정칙 격자 칸 중앙으로 보간해 3D 지형과 지층 단면의 톱니 현상을 없애는 전처리 | `Volume/NodeResample.cs` |
| 굽기 (베이킹) | `gaia bake`, `Bake/` | 3D 샘플 함수와 행성 묶음을 읽어 Godot 엔진용 파일(`heightmap.bin`, `caves.glb`, `strata.u8`, `globe.json` 등)로 변환·저장하는 작업 | `Bake/Corridor.cs`, `Bake/Globe.cs` |
| 높이맵과 프랙탈 디테일 | `heightmap.bin`, `heightmap_detail.bin` | 회랑 지표를 2 m 간격으로 저장한 기본 높이맵과, 25 m 유역 격자가 표현하지 못하는 50 m 미만의 미세 거칠기를 시각용으로 덧붙인 높이맵(솔버·점수표와 무관) | Godot 1번·8번 레이어 |
| 재질 볼륨과 보기용 층리 | `strata.u8`, `<암석>_dark_bed` | 회랑 지하 약 300 m까지의 암석 번호를 4 m × 4 m × 2 m 복셀마다 저장한 3D 배열과, 단면 가독성을 위해 두꺼운 퇴적층 안에 15 m 주기로 넣은 명암 줄무늬 | Godot 6번 지층 단면 레이어 |
| 동굴 메시와 입구 구멍 | `caves.glb`, `cave_mouth.bin` | 등위면 추출(Marching Cubes 계열)로 생성한 동굴 내벽 3D 메시와, 지표 지형 및 충돌면에 입구·싱크홀 구멍을 뚫어 걸어 들어갈 수 있게 하는 거리 맵 | Godot 5번·7번 레이어, `Scripts/CaveCollision.cs` |
| 단면 칼 | `X` 키 (`cross_section.gdshader`) | 카메라 앞 수직 평면으로 지형·물·동굴을 잘라 내고 그 단면에 땅속 지층과 2층 지하수면을 실시간으로 그려 주는 뷰어 기능 | Godot 회랑 장면 (`X`, `[`, `]`) |
| 지형 청크와 LOD | `HeightmapLoader.BuildChunkArrays` | 지형 메시를 64 × 64칸 조각(청크)으로 나누고, 화면 오차가 1 픽셀 미만이 되는 먼 거리부터 2~32칸 간격의 단순화 메시(LOD)로 렌더링해 프레임 속도를 높이는 기법(가장자리 틈은 30 m 스커트 벽으로 차폐) | [engine/README.md](../engine/README.md) |
| 엔진 베이킹 폴더 | `engine/baked/` | CLI(`--engine`)나 스튜디오('Godot로 보기')가 엔진에서 바로 열 수 있도록 결과 파일을 복사해 두는 작업 폴더(Git 추적 제외) | `engine/baked/` |

---

## 7. 검증과 비교 도구

| 용어 | 코드·설정 식별자 | 뜻 | 확인 위치 / 관련 문서 |
|---|---|---|---|
| 점수표 | `Scorecard.Build`, `scorecard.json` | 행성 지도(16개 항목)와 히어로 유역(13개 항목)의 물리 규칙 준수 여부 및 통계 지표를 채점한 결과표 | 스튜디오 '개요' 탭 |
| `forced` / `emergent` / `check` / `self` | `MetricKind` | 지표의 네 가지 분류. 입력 설정이 결과를 거의 정하는 `forced`, 시뮬레이션으로 창발해 지구 유사성의 근거가 되는 `emergent`, 수렴·격자 정렬 등을 재검증하는 `check`, 코드 무결성을 확인하는 자기 검사 `self` | 점수표, [CLAUDE.md](../CLAUDE.md) 2.5절 |
| 지구 기준 파일 | `configs/reference/earth.json`, `gaia earth-ref` | 7종의 실제 지구 원자료(약 4.5 GB: ETOPO, CHELSA, 건조 지수, RiverATLAS, OCTOPUS, GLO-90, AfriSAR)를 한 번 읽어 분포·곡선·집계표만 추출해 커밋해 둔 43 kB 요약 기준 파일. 원자료를 내려받지 않은 환경에서도 비교 탭이 즉시 동작 | [configs/reference/README.md](../configs/reference/README.md), 스튜디오 '진짜 지구와 비교' 탭 |
| 닮은 정도 (유사도 점수) | `score` (0~100) | 스튜디오 '진짜 지구와 비교' 탭에서 생성 지표와 실제 지구 지표의 일치도를 0~100으로 환산한 값(분포 겹침 면적, 배수 비율 $2^{-|\log_2(\text{생성}/\text{지구})|}$, 지구 표본 내 분위수 중심도 사용) | [studio.md](studio.md) '진짜 지구와 비교' |
| 방법 비교 | `gaia compare`, `Compare/` | 12.8 km 평면 격자에서 기존 지형 생성 기법 10종(fBm, Ridged, 유압 침식, 시간 적분 Stream Power, 지형 퀼팅 등)과 Gaia를 동일 시드·동일 지표로 비교하고 중간 생성 단계를 시각화하는 도구 | [compare.md](compare.md), 스튜디오 상단 '방법 비교' |
| 노이즈 비교본 | `gaia noise`, `NoiseWorld/` | Gaia와 동일한 행성 설정·프로필·시드에서 물리 시뮬레이션 없이 다중 옥타브 노이즈만으로 행성 전체·히어로·회랑·지구본을 생성해 Godot의 같은 화면에서 맞비교하는 대조용 월드 | [noise_world.md](noise_world.md), Godot 시작 화면 |
| 골든 파일과 출력 해시 테스트 | `tests/golden/data/`, `run_digest_tiny_seed0.json` | 초기 Python 생성기와의 비트 단위 일치성을 검증하는 단위 테스트 기준 데이터(골든 파일)와, `tiny` 프로필 시드 0 전체 실행 산출물 133개 파일의 SHA-256 해시 회귀 테스트(`RunDigestTests`) | [tests/golden/data/README.md](../tests/golden/data/README.md), [tests/fixtures/README.md](../tests/fixtures/README.md) |
| 매개변수 데이터 학습 | `configs/learned/` | 딥러닝이 아니라 실제 지구 관측 데이터(GLO-90, RiverATLAS, OCTOPUS)로부터 하천 침식 매개변수($\theta$, $k_s$, $S_{\text{crit}}$)를 역산해 설정 파일로 저장하는 계획 단계의 보정 절차(현재는 문헌 기본값과 수동 보정값 사용) | [configs/learned/README.md](../configs/learned/README.md), [roadmap.md](roadmap.md) |
