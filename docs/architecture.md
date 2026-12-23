# 코드베이스 구조와 작동 원리 안내서

> 이 문서는 Gaia 저장소가 무엇을 만드는 프로젝트이고, 코드가 어떤 순서와 원리로 돌아가는지 처음부터 끝까지 설명합니다. 지각판 운동·기후·암석 물성에서 출발해 행성 전체(약 19.5 km 간격)부터 직접 걸어 다니는 지형(2 m 간격)까지 세 단계 해상도로 지표와 땅속 구조를 이어서 계산합니다. 별도 표기가 없는 칸 크기와 칸 수는 노트북 기본 설정(`laptop` 프로필, 지구 크기 행성) 기준이며, 같은 설정과 시드로 만든 결과가 바이트 단위까지 일치한다는 보장은 동일한 운영체제와 CPU 아키텍처 안에서 성립합니다.

---

## 직접 돌려 보기

저장소 루트에서 아래 명령을 차례로 복사해 실행하면, 가장 작은 설정으로 행성부터 3D 뷰어용 파일까지 생성하고 비교 도구와 노이즈 비교본까지 확인할 수 있습니다. `uv run gaia`는 파이썬 패키지 관리 도구인 `uv`로 실행하는 명령줄 입구(`src/gaia_studio/cli.py`)이며, 변경된 C# 코드가 있으면 `src/Gaia.Cli`를 자동으로 빌드한 뒤 호출합니다.

```bash
# 1. 가장 작은 프로필(tiny)로 행성 → 히어로 유역 → 회랑 → 지구본 한 번에 만들기
uv run gaia all --profile tiny --out out/tiny

# 2. 생성 결과로 요약 그림 9장과 요약 JSON 뽑기
uv run gaia figures results out/tiny

# 3. 기본 비교 설정 12개(생성 방법 11종 + 매개변수 변형 1종)를 64 × 64 격자에서 실행하고 표로 출력하기
uv run gaia compare run --param grid.n=64 --seeds 0 --out out/compare/try
uv run gaia compare list --set try

# 4. 같은 시드·크기의 대조용 노이즈 비교본 만들기
uv run gaia noise --profile tiny --seed 0 --out out/tiny-noise
```

- **정상 실행 확인:**
  - 1번 명령은 마지막 줄이 `[전체] 끝: 1.1 s → out/tiny` 형태로 끝나며, `out/tiny/` 아래에 `planet/`, `hero/`, `corridor/`, `globe/` 네 폴더가 생성됩니다. 채점 결과는 `planet/scorecard.json`과 `hero/scorecard.json`에 저장됩니다.
  - 2번 명령은 마지막 줄에 `그림을 썼습니다: out/tiny/figures`를 출력하고, 해당 폴더에 `planet_layers.png`, `hero_map.png`, `cross_section.png` 등 PNG 그림 9장과 `summary.json`을 생성합니다.
  - 3번 `compare run`은 `[비교] 끝: 0.5 s → out/compare/try` 형태로 끝나고, `compare list`는 `== 시드 0` 아래에 머리글과 12줄의 비교 표(생성 시간과 기복, 웅덩이 비율, 하천 밀도 등 지표 12개)를 출력합니다.
  - 4번 명령은 `[노이즈] 끝: … s → out/tiny-noise`로 끝나며, Godot 뷰어에서 바로 열 수 있는 `corridor/`, `globe/`와 메타데이터 `noise/manifest.json`을 생성합니다.
- **소요 시간:** C# 빌드가 끝난 MacBook Air M3(8코어, 16 GB RAM) 기준으로 1번 약 2초, 2번 약 7초, 3번 `compare run` 약 2초, 4번 약 1~2초가 걸립니다(최초 실행 시에는 C# 빌드 시간이 추가됩니다).

---

## 1. 이 프로젝트가 하는 일과 핵심 아이디어

### 1.1 왜 노이즈 대신 물리 법칙으로 지형을 푸는가

기존 절차적 지형 생성기는 대부분 무작위 무늬(노이즈)를 여러 겹 포개 산처럼 보이는 울퉁불퉁한 표면을 만듭니다. 계산은 빠르지만 두 가지 근본적인 한계가 남습니다.

1. **물길이 바다까지 이어지지 않습니다.** 노이즈로 만든 지형에 빗물을 흘려보내면 사방이 더 높은 땅에 둘러싸인 웅덩이에 물이 갇혀 바다까지 빠져나가지 못합니다.
2. **지표와 땅속이 따로 놉니다.** 산 모양을 먼저 그리고 강·호수·동굴·지층을 나중에 덧칠하기 때문에, 왜 그 자리에 절벽이 서고 왜 그 높이에 동굴이 뚫렸는지 물리적 인과 관계가 맞지 않습니다.

Gaia는 노이즈 무늬를 쌓는 대신 **지각판이 땅을 밀어 올리는 융기 속도, 비가 내려 흐르는 물길, 암석의 침식 저항성**이라는 세 가지 물리 조건에서 출발합니다.

### 1.2 수천만 년을 적분하지 않고 평형 지형을 바로 구하기

실제 산맥은 수백만 년에서 수천만 년에 걸쳐 자랍니다. 이를 짧은 시간 간격으로 쪼개 순서대로 적분하면 행성 하나를 만드는 데 몇 시간이 걸립니다.

하지만 충분히 오래 자란 산맥은 땅이 솟아오르는 속도와 강물이 깎아 내리는 속도가 같아지면서 높이가 더 이상 크게 바뀌지 않는 평형에 이릅니다. Gaia는 시간을 한 걸음씩 돌리는 대신, 처음부터 융기 속도와 침식 속도가 균형을 이룬 **정상상태(steady state)** 방정식을 직접 풉니다. 해안선(`0 m`)에서 출발해 상류로 한 칸씩 거슬러 올라가며, 그 칸에 모인 유량과 암석 종류가 결정하는 평형 경사를 차곡차곡 적분해 고도를 구합니다.

### 1.3 행성 전체에서 발밑까지 이어지는 3단계 해상도 사다리

지구 크기 행성 전체를 보행 수준인 2 m 격자로 한 번에 나누면 칸 수가 약 128조 개($1.28 \times 10^{14}$, 지구 표면적 약 5.1억 $\text{km}^2 \div 4\text{ m}^2$)에 달합니다. 칸마다 4바이트 고도 하나만 저장해도 약 510 TB가 필요해 일반 컴퓨터 메모리에 담을 수 없습니다. 그래서 Gaia는 해상도를 세 단계 스케일로 나누어 필요한 영역만 정밀하게 확대합니다. 이 세 스케일(`L0`·`L2`·`L3`)은 3장에서 설명하는 한 스케일 내부의 계산 순서(1~4단계)와는 다른 개념입니다.

| 스케일 | 코드 표기 | 계산 범위 | 칸 간격 (`laptop` 기준) | 격자 크기 | 일상 크기 비유 |
|---|---|---|---|---|---|
| 거시: 행성 전체 지도 | `L0` | 반지름 6,371 km 구면 전체 | 약 19.5 km | $6 \times 512^2 = 1,572,864$칸 | 한 칸 폭이 서울 남북 길이(약 30 km)의 3분의 2 |
| 중간: 히어로 유역 지도 | `L2` | 행성에서 고른 강 유역 하나 $32\text{ km} \times 32\text{ km}$ | 25 m | $1280 \times 1280 = 1,638,400$칸 | 전체는 서울만 한 정사각형, 한 칸은 25 m 수영장 레인 길이 |
| 미시: 3D 보행 회랑 | `L3` | 히어로 유역 안에서 고른 $6\text{ km} \times 1\text{ km}$ 구역 | 높이맵 2 m / 재질 볼륨은 수평 4 m, 수직 2 m | $3001 \times 501$ 표본 (높이맵) | 전체 넓이는 여의도의 약 2배, 한 칸은 사람 키 수준 |

행성 지도(`L0`)에서 구한 융기 속도, 강수량과 유출, 지층 순서와 깎인 두께, 유역 출구 고도를 **히어로 유역(`L2`)**이 경계조건으로 물려받아 동일한 지형·수문 법칙으로 다시 풉니다. **회랑(`L3`)**은 히어로 유역의 계산 결과를 2 m 간격 높이맵과 3D 메시·재질 볼륨으로 구워 냅니다. 덕분에 궤도에서 본 산맥과 걸어 다니며 마주치는 절벽·동굴이 동일한 융기율과 지층 기둥에서 일관되게 나옵니다.

---

## 2. 코드베이스 전체 구조와 역할 분담

이 저장소는 **C# 지형 생성기**, **Godot 3D 뷰어**, **Python 웹 스튜디오 및 연구·도구 스크립트** 세 부분으로 구성됩니다. 스튜디오와 생성기는 디스크에 저장된 묶음(번들: `manifest.json`과 필드별 배열 파일을 모은 결과 폴더)으로만 데이터를 주고받습니다. Godot 엔진은 미리 구운 파일을 읽어 렌더링하며, 엔진 시작 화면에서는 생성기 라이브러리(`src/Gaia`)를 직접 호출해 새 행성이나 노이즈 비교본을 만들 수도 있습니다.

```mermaid
flowchart TD
    CFG["configs/<br/>행성 설정 · 해상도 프로필 · 비교 · 지구 기준 파일"] --> CLI["src/Gaia.Cli & src/Gaia/<br/>C# 지형 생성기 (.NET 10)"]
    STUDIO["src/gaia_studio/<br/>Python 웹 스튜디오 & gaia 명령 입구"] -->|"CLI 실행 · 진행 로그 파싱"| CLI
    CFG -->|"reference/earth.json 읽기"| STUDIO
    CLI -->|"묶음 및 베이킹 파일 저장 (.npy, .npz, .bin, .glb, .json)"| OUT[("out/<br/>planet · hero · corridor · globe · noise · compare")]
    OUT -->|"지도 · 점수표 · 지구 비교 통계 읽기"| STUDIO
    OUT -->|"구운 회랑 · 지구본 파일 읽기"| GODOT["engine/<br/>Godot 4.7.2 .NET 3D 뷰어"]
    GODOT -->|"시작 화면에서 src/Gaia 직접 호출"| CLI
    OUT -->|"요약 그림 생성 · 묶음 점검"| FIG["src/Gaia.Figures/ & tools/<br/>결과 그림 · 묶음 진단 도구"]
```

### 2.1 폴더별 핵심 파일과 역할

| 폴더 / 프로젝트 | 언어 | 역할 | 핵심 파일 |
|---|---|---|---|
| `src/Gaia/` (`Gaia.csproj`) | C# (.NET 10) | 행성·히어로 유역·회랑·지구본·노이즈 비교본을 계산하고 파일로 굽는 핵심 라이브러리 | `Pipeline.cs`, `Runs.cs`, `Core/Config.cs`, `NoiseWorld/NoiseRuns.cs` |
| `src/Gaia.Cli/` (`Gaia.Cli.csproj`) | C# (.NET 10) | `planet`, `hero`, `bake`, `all`, `noise`, `compare`, `figures` 명령을 실행하는 콘솔 진입점(`globe`는 `bake`·`all`·`noise`가 함께 생성) | `Program.cs`, `CompareCommand.cs`, `FiguresCommand.cs` |
| `src/Gaia.Figures/` (`Gaia.Figures.csproj`) | C# (.NET 10) | `gaia figures`가 출력하는 요약 그림(행성 레이어, 고도 분포, 히어로 지도, 지질 단면, 3D 조감도) 생성 | `ResultFigures.cs`, `PlanetFigures.cs`, `HeroFigures.cs` |
| `engine/` (`Gaia.Engine.csproj`) | C# (Godot 4.7.2 .NET) | 시작 화면에서 행성·노이즈 비교본을 생성하고, 구운 회랑과 지구본을 3D로 탐색하며 단면 칼로 땅속을 확인하는 뷰어 | `Scripts/StartMenu.cs`, `Scripts/Main.cs`, `Scripts/BakedLayers.cs`, `Scripts/StrataVolume.cs`, `Scripts/GlobeMain.cs` |
| `src/gaia_studio/` | Python 3.13 | 브라우저에서 매개변수를 조정하고 지도·점수표·'진짜 지구와 비교'·'방법 비교'를 확인하는 로컬 웹 스튜디오(`127.0.0.1:8765`), `gaia` 명령 입구 및 `gaia earth-ref` 기준 파일 생성기 | `cli.py`, `server.py`, `jobs.py`, `params.py`, `views.py`, `earth.py`, `earthref.py` |
| `configs/` | TOML & JSON | 행성 설정(`planets/earth.toml`, 화성 크기 `planets/mars.toml`, 반지름 10 km 소행성급 `planets/small10.toml`), 해상도 프로필(`profiles/`의 `tiny`·`laptop`·`lab`), 방법 비교 설정(`compare/default.toml`), 노이즈 비교본 설정(`noise/default.toml`), 실제 지구 7종 자료 요약 기준 파일(`reference/earth.json`), 데이터 역산 학습값 자리(`learned/`, 현재 비어 있음) | `planets/earth.toml`, `planets/small10.toml`, `profiles/laptop.toml`, `noise/default.toml`, `reference/earth.json` |
| `tests/` | C# & Python | C# 단위·골든 대조·출력 해시 테스트(`tests/Gaia.Tests/`)와 Python 파이프라인·스튜디오·지구 비교·엔진 통합 테스트(`tests/test_*.py`) | `Golden.cs`, `RunDigestTests.cs`, `test_pipeline.py`, `test_earth.py`, `test_engine.py` |
| `analysis/` & `data/` | Python | `analysis/`는 설계도 수치를 뒷받침하기 위해 실행한 일회성 연구 스크립트(AfriSAR 숲·지형 분석, 스케일 사다리 계산 등)이며 생성기·스튜디오에서 호출하지 않습니다. `data/`는 내려받은 실제 지구 원자료 보관 폴더로 Git 추적에서 제외합니다(`data/pilot/`, `data/external/afrisar/`) | `analysis/scale/scale_ladder_calcs.py`, `analysis/afrisar/`, `analysis/dem_catalog/` |
| `tools/` | Python & C# | 개발 환경 점검(`doctor.py`), 파일럿 데이터 다운로드(`download_pilot.py`), 저장된 묶음 점검(`plausibility_audit.py`), 연산 속도 벤치마크(`ComputeBench/`) | `doctor.py`, `download_pilot.py`, `plausibility_audit.py` |

- **세 가지 행성 프리셋(`configs/planets/`):** 기본값 `earth.toml`(반지름 6,371 km) 외에 `mars.toml`은 화성 반지름(3,389.5 km)·밀도·자전 주기·바닷물 부피·지각 세기 한계 고도만 변경한 설정입니다. `small10.toml`은 반지름 10 km(표면적 약 $1,257\text{ km}^2$, 서울의 약 2.1배) 소행성급 천체로, `laptop` 프로필에서 `L0` 한 칸이 약 31 m가 되어 행성 단계(`gaia planet`)만으로 보행 수준 해상도를 테스트할 때 쓰며 해수면은 바닷물 부피 대신 목표 바다 비율(`ocean.target_fraction`)로 정합니다.

### 2.2 `src/Gaia/` 내부 모듈 지도

C# 생성기 라이브러리(`src/Gaia/`)는 역할과 계산 단계에 따라 **14개 하위 폴더**로 나뉩니다.

1. **`Core/`**: 정육면체 여섯 면을 구면으로 투영한 큐브스피어와 평면 격자 그래프(`Cubesphere.cs`, `Graph.cs`), 구면 보간과 대표점 들로네 보간(`Resample.cs`, `NodeStencil.cs`), 최단 거리(`Distance.cs`), 시드 기반 결정론적 정수 해시(`Hashing.cs`)와 노이즈(`Noise.cs`), 설정 파서(`Config.cs`), 스레드 수 독립 병렬 반복(`Parallelism.cs`).
2. **`IO/` & `Numerics/`**: `.npy`/`.npz` 배열 입출력(`IO/Npy.cs`, `IO/Npz.cs`), TOML·JSON 파서(`IO/Toml.cs`, `IO/PyJson.cs`), 그리고 `numpy`·`scipy`와 동일한 부동소수점 연산 순서를 재현하는 수치 모듈(`NpMath.cs`, 짝지어 더하기 `NpReduce.cs`, 3차원 벡터 연산 `LinAlg.cs`, 근 찾기 `Interp.cs`, 최근접 이웃 탐색 `KdTree.cs`).
3. **`Planet/`**: 지각판 분할(`Plates.cs`), 지각 두께와 Airy 기준 고도(`Crust.cs`), 물 부피 또는 목표 면적 비율 기반 해수면(`Ocean.cs`), 판 경계 융기·침강 속도(`Uplift.cs`), 판이 바위를 누르는 방향(`Stress.cs`), 화산의 자리(`Volcanoes.cs`), 두 바다 판이 부딪치는 곳에서 지각이 두꺼워져 생기는 화산섬 줄(`IslandArcs.cs`), 대륙 둘레의 얕은 바다와 섬(`Shelf.cs`), 대륙에서 떨어져 나간 조각(`Fragments.cs`), 큰 강 앞바다 메우기(`RiverShelf.cs`), 위도·고도 기반 강수·기온·유출(`Climate.cs`), 바람이 바다에서 실어 온 물기(`Moisture.cs`), 거친 격자에서 `L0`로의 재료 전달(`Materials.cs`), 빙하 침식 범위 판정(`Glaciation.cs`), 기온과 건조 지수로 육상 생태계 9종(빙원·툰드라·북방림·온대 활엽수림·초원·관목지·사막·사바나·열대우림)을 분류하는 바이옴(`Biomes.cs`), 그리고 해수면 수온·해빙·하구 탁수 확산·파랑 노출도·해저 퇴적물·해안 지형 등 해양·해안 환경 필드 6종을 계산하는 `SeaFields.cs`.
4. **`Geology/`**: 암석 12종의 침식·경사·투수율 물성표와 온도별 변성 규칙(`Rocks.cs`), 판 경계 거리에 따른 3종 층서 템플릿·습곡·지층 기둥 생성(`Model.cs`), 대륙 안쪽의 퇴적층 두께(`SedimentCover.cs`), 용암이 넓게 덮은 땅(`LavaFields.cs`), 그리고 섭입대 화산호 광맥 가능성(`prospect_lode`)과 하류 퇴적 사금 가능성(`prospect_placer`)을 계산하는 `Prospects.cs`.
5. **`Hydro/`**: Priority-Flood 웅덩이 메우기(`Depressions.cs`), D8 물길 방향 선택(`Routing.cs`), 상류 면적·유량·퇴적물 누적(`Accumulate.cs`), 유역·하천 구간 추출(`Network.cs`), 분지별 유입량과 수면 증발량을 비교해 월류·합병(Fill–Spill–Merge)과 내륙 닫힌 호수(`lake_closed`)를 판정하는 `LakeBalance.cs`.
6. **`Landscape/`**: 정상상태 지형 고도를 푸는 `Solver.cs`, 바다로 물이 못 나가는 분지를 고르는 `InlandBasins.cs`, 강가의 평평한 바닥을 만드는 `ValleyFloor.cs`, 추운 산의 골짜기를 U자로 넓히고 머리에 우묵한 자리를 파는 `GlacialValleys.cs`, 빙하의 끝과 옆에 둑을 쌓는 `Moraines.cs`, 산지 출구에 부채꼴 퇴적층을 얹는 선상지(`Fans.cs`), 가파른 골짜기에 암석 붕괴 둑과 상류 충적 평지를 만드는 `Dams.cs`, 열곡 침강지와 빙하 침식지에 호수 분지를 파고 얕은 웅덩이를 메우는 `Hollows.cs`, `L0` 칸 내부의 능선–골짜기 높이 차를 추정하는 아격자 기복(`Relief.cs`), 히어로 유역 초기 지형을 4배 거친 격자에서 먼저 구하는 `Warmstart.cs`.
7. **`Subsurface/`**: 강·호수 수면과 수력 기하학 기반 강폭·수심(`Water.cs`), 토양·충적층 두께와 맨 암반 판정(`Soil.cs`), 투수율 기반 2층 지하수면(`Groundwater.cs`), 석회암·대리암 내 2단 동굴 고도와 입구(`Caves.cs`), 히어로 유역에서 지하수면 위에 뜬 작은 개울이 싱크홀로 사라졌다가 큰 강가 샘으로 솟아나는 카르스트 복류 하천(`KarstStreams.cs`), 싱크홀에서 샘까지 합류하는 3D 동굴 통로망(`CaveNetwork.cs`).
8. **`Hero/` & `Volume/`**: 히어로 유역 최적 후보지를 고르는 `Finder.cs`, 구면 조각을 접평면 격자로 펼치는 `Domain.cs`, `L0` 경계조건을 받아 2~4단계를 25 m 격자로 다시 푸는 `Refine.cs`, 행성 없이 평면 유역만 바로 생성하는 `Flat.cs`, 흔들린 대표점 값을 정칙 칸 중앙으로 재배치하는 `Volume/NodeResample.cs`, 임의의 3D 좌표 $(x, y, z)$에서 재질·물·동굴 거리를 질의하는 `Volume/Sample.cs`(`HeroVolume`).
9. **`Bake/`, `Metrics/`, `Compare/`, `NoiseWorld/`**: 묶음 입출력(`Bake/Bundle.cs`), Godot 뷰어용 회랑·지구본 베이킹(`Bake/Corridor.cs`, `Bake/Globe.cs`, 프랙탈 미세 거칠기 `Bake/Detail.cs`), 행성 16개·히어로 13개 지표를 채점하는 점수표(`Metrics/Scorecard.cs`), 기존 지형 생성 기법 10종과 Gaia를 동일 평면 격자에서 비교하는 `Compare/CompareRunner.cs`, 그리고 물리 시뮬레이션 없이 노이즈만으로 동일 규격의 대조용 행성·회랑·지구본을 생성하는 `NoiseWorld/NoiseRuns.cs`.

---

## 3. 세 갈래 인과 사슬과 4단계 생성 파이프라인

생성 파이프라인(`src/Gaia/Pipeline.cs`)은 세 갈래 인과 사슬(뼈대·조각·내부)을 따라 한 스케일의 지형을 네 단계로 계산합니다. 1단계는 재료(판·지각·융기·기후·지질), 2단계는 정상상태 솔버, 3단계는 후처리(선상지·산사태 둑·호수 분지·호수 물수지·아격자 기복), 4단계는 수면·땅속·파생 환경 필드입니다. 실행 로그의 `[1단계]`~`[4단계]`가 이 순서에 대응하며, 히어로 유역(`L2`)은 `L0` 재료를 물려받아 2~4단계를 25 m 격자에서 다시 실행합니다.

```mermaid
flowchart LR
    subgraph C1["1단계 재료 (사슬 1 + 기후 + 사슬 2 암석)"]
        T["판 · 지각 · 해수면 · 융기 속도 U"]
        CL["위도대 강수량 P · 기온 · 유효 유출 R_eff"]
        G["3D 지층 기둥 · 암석 물성 (K 배율, S_crit)"]
    end
    subgraph C2["2단계 솔버 & 3단계 후처리 (사슬 2)"]
        H["웅덩이 메우기 · D8 물길 · 유량 Q"]
        S["하천 + 사면 평형 경사 결합 · 층 경계별 적분"]
        F["선상지 · 산사태 둑 · 호수 분지/물수지 · 아격자 기복"]
    end
    subgraph C3["4단계 땅속 & 파생 필드 (사슬 3 + 생태·자원)"]
        W["호수 · 강 수면 · 카르스트 복류"]
        WT["토양 두께 · 2층 지하수면 · 2단 동굴"]
        ENV["바이옴 9종 · 광상 가능성 · 해양/해안 필드 6종"]
    end
    C1 --> C2 --> C3
    C3 -->|"융기 · 유출 · 지층 · 출구 고도 · 외부 유입량 전달"| HERO["히어로 유역(L2): 2~4단계를 25 m 격자로 재계산<br/>→ 회랑(L3) & 지구본 굽기"]
```

---

### 3.1 1단계: 행성 재료와 3D 지층 만들기 (`Planet/` & `Geology/`)

#### ① 큐브스피어 격자와 노드 흔들기 (`Core/Cubesphere.cs`, `Core/Graph.cs`)

구면 행성에 위도·경도 격자를 씌우면 극지방에서 칸이 좁아지고 한 점으로 쏠립니다. 이를 막기 위해 정육면체 여섯 면($+X, -X, +Y, -Y, +Z, -Z$)을 각각 $n \times n$ 격자로 나눈 뒤 등각 탄젠트 투영($u = \tan(\frac{\pi}{4}\xi)$)으로 구면에 펼친 **큐브스피어**를 씁니다. 한 면 안에서 최대 칸 면적이 최소 칸 면적의 약 1.41배(면당 512칸 기준)에 그쳐 전 지구에서 격자 크기가 고릅니다.

정칙 바둑판 격자에서 8방향 이웃으로만 물을 흘리면 강줄기가 가로·세로·$45^\circ$ 대각선 축을 따라 곧게 뻗는 격자 편향이 생깁니다. 이를 막기 위해 각 칸의 대표 계산점을 격자 중심에서 무작위로 옮기는 **노드 흔들기(jitter)**를 적용합니다. `landscape.jitter = 1.0`이면 가로·세로 최대 반 칸($\pm 0.5$칸)까지 흔들며, 옮겨진 대표점 사이의 실제 거리 $d_{cc'}$(구면에서는 대원 거리)를 `CellGraph.Dist`에 저장해 모든 경사 계산에 사용합니다.

#### ② 판 운동과 거친 지각평형 (`Planet/Plates.cs`, `Planet/Crust.cs`, `Planet/Ocean.cs`, `Planet/Uplift.cs`)

먼저 저해상도 거친 구면 격자(`profile.grid.coarse_n_per_face`, `laptop` 기준 면당 $128 \times 128$칸, 칸 간격 약 78 km로 제주도 동서 길이보다 조금 김)에서 지각판을 나눕니다. 구면에 씨앗 점 12개(`plates.count`)를 뿌리고 노이즈로 왜곡한 거리 기준으로 가장 가까운 씨앗에 칸을 배정해 구불구불한 판 경계를 만듭니다. 대륙 지각 마스크(`Crust.ContinentMask`)는 판과 독립된 노이즈 상위 40%(`plates.continental_area_fraction`) 면적으로 채우고, 각 판에 회전축과 각속도를 부여해 판 경계를 수렴(충돌·섭입), 발산(해령·열곡), 변환 경계로 분류합니다.

이어서 대륙·해양 지각의 두께·밀도 차이에 따른 Airy 지각평형과 해양저 나이-수심 공식(Parsons & Sclater 1977)으로 기준 고도를 구합니다. 지구 바닷물 총부피($1.335 \times 10^{18}\text{ m}^3$, `ocean.water_volume_m3`)를 가장 낮은 해저부터 채운 높이를 해수면으로 삼아 바다와 육지를 나눕니다(`small10.toml`처럼 `ocean.target_fraction`이 설정된 경우에는 목표 바다 면적 비율로 해수면을 결정합니다).

그다음 칸마다 땅이 솟아오르는 **융기 속도** $U$($\text{m/yr}$)를 정합니다. 모든 대륙·육지 칸에 안정 대륙(크라톤) 기본 깎임 속도인 $0.005\text{ mm/yr}$(100만 년에 5 m, `uplift.craton_erosion_m_per_myr`)를 깔고 판 경계 조산대 띠에서 융기를 더합니다. 해양판이 파고드는 섭입대 상판에서는 마주 오는 수렴 속도의 $0.03$배(`uplift.orogen_factor`), 대륙끼리 부딪히는 충돌대에서는 $0.04$배(`uplift.collision_factor`)로 솟으며, 대륙 내부 발산 경계(열곡) 양쪽 50 km 이내에서는 땅이 침강합니다(`uplift.rift_subsidence_m_per_yr`). 예를 들어 수렴 속도가 $5\text{ cm/yr}$이면 노이즈 변조 전 기준 섭입 산맥은 $1.5\text{ mm/yr}$(1,000년에 1.5 m), 충돌대는 $2.0\text{ mm/yr}$로 융기합니다. 섭입 산맥은 해구에서 약 200 km 떨어진 화산호 띠에서 가장 빠르게 솟고 가우스 폭 80 km(`uplift.orogen_width_m`)로 감쇠하며, 충돌대는 경계 위에서 최대이고 가우스 폭 100 km(`uplift.collision_width_m`)로 줄어듭니다.

#### ③ 위도와 고도로 정하는 가벼운 기후 (`Planet/Climate.cs`)

대기의 흐름은 풀지 않습니다. 강수량 $P$는 적도와 중위도(위도 52° 부근)에 비가 많은 위도 띠 공식에, 바람이 바다에서 실어 온 물기(`Moisture.cs`)와 공간 노이즈를 곱해 만듭니다. 물기는 바다 위에서 차고, 땅 위를 지나거나 산을 넘으면 줄어듭니다. 그래서 대륙 안쪽과 산맥 너머가 마릅니다. 거리와 강수의 크기는 지구 육지의 강수에 맞춘 값입니다([pipeline.md](pipeline.md) 4.5절).

기온 $T$는 적도 27 °C에서 극지 −25 °C까지 위도에 따라 낮아지고, 고도가 1 km 높아질 때마다 6.5 °C씩 감소합니다(예: 위도 45°, 고도 1,000 m이면 −5.5 °C).

수분이 충분할 때 증발할 수 있는 최대량인 잠재 증발산($\text{PET}$)은 $\text{PET} = 0.055 \times \max(T, 0) + 0.1\text{ m/yr}$로 두고, 실제 증발산량을 뺀 나머지인 유출량 $R$($\text{m/yr}$)을 Budyko 곡선으로 구합니다(예: $P = 1.0\text{ m/yr}$, $\text{PET} = 1.0\text{ m/yr}$이면 $R \approx 0.31\text{ m/yr}$). 사막에서 유출이 0에 가까워져 산이 비현실적으로 수십 km까지 솟는 현상을 막기 위해, 침식 계산용 유효 유출량에는 바닥값을 둡니다: $R_{\text{eff}} = \max(R,\ 0.1 \times P,\ 0.01\text{ m/yr})$.

#### ④ 3D 지층 기둥과 12종 암석 물성 (`Geology/Rocks.cs`, `Geology/Model.cs`)

지형을 다 만든 뒤 표면에 줄무늬 색만 칠하는 대신, 침식을 풀기 전에 각 칸 지하에 어떤 암석이 몇 m 두께로 놓여 있는지(3D 지질 기둥)를 먼저 세웁니다(`Model.GenerateGeology`). 암석 물성표에는 12종이 정의되어 있으며 각각 침식 계수 배율($K$, 클수록 잘 깎임), 산비탈이 무너지지 않고 버티는 임계 경사($S_{\text{crit}}$), 투수율($\log_{10} k$, $k$ 단위는 $\text{m}^2$), 용해성 여부(`Rocks.Soluble`, 석회암·대리암만 참)가 다릅니다.

| 번호 | 암석 이름 | $K$ 배율 (무차원) | 임계 경사 $S_{\text{crit}}$ (각도) | 투수율 $\log_{10} k$ | 용해성 | 생성 위치 및 역할 |
|---|---|---|---|---|---|---|
| 0 | 충적층 (`alluvium`) | $3.0$ | $0.4$ (약 $22^\circ$) | $-10.9$ | 아니요 | 완만한 큰 강이 쌓은 모래·자갈층(`HeroVolume`이 지표 아래 배치) |
| 1 | 사암 (`sandstone`) | $0.5$ | $0.75$ (약 $37^\circ$) | $-12.5$ | 아니요 | 퇴적층 |
| 2 | 셰일 (`shale`) | $2.0$ | $0.5$ (약 $27^\circ$) | $-16.5$ | 아니요 | 퇴적층. 물이 거의 통하지 않아 상부 지하수를 받치는 난투수층 |
| 3 | 석회암 (`limestone`) | $0.6$ | $0.8$ (약 $39^\circ$) | $-11.8$ | **예** | 퇴적층. 카르스트 동굴과 복류 하천이 발달하는 탄산염암 |
| 4 | 화강암 (`granite`) | $0.3$ | $0.8$ (약 $39^\circ$) | $-14.1$ | 아니요 | 모든 지질 기둥의 최하부 기반암 |
| 5 | 화산암 (`volcanic`) | $0.5$ | $0.75$ (약 $37^\circ$) | $-12.5$ | 아니요 | '기반암 + 화산호' 템플릿의 최상부 800 m |
| 6 | 점판암 (`slate`) | $0.8$ | $0.7$ (약 $35^\circ$) | $-14.1$ | 아니요 | 셰일이 250 °C 이상 매몰 온도에서 변성된 암석 |
| 7 | 편암 (`schist`) | $0.6$ | $0.7$ (약 $35^\circ$) | $-14.1$ | 아니요 | 셰일이 400 °C 이상에서 변성된 암석 |
| 8 | 편마암 (`gneiss`) | $0.35$ | $0.8$ (약 $39^\circ$) | $-14.1$ | 아니요 | 셰일(600 °C 이상) 또는 화강암(650 °C 이상)이 고온 변성된 암석 |
| 9 | 대리암 (`marble`) | $0.5$ | $0.8$ (약 $39^\circ$) | $-11.8$ | **예** | 석회암이 350 °C 이상에서 변성된 용해성 암석 |
| 10 | 규암 (`quartzite`) | $0.25$ | $0.85$ (약 $40^\circ$) | $-14.1$ | 아니요 | 사암이 350 °C 이상에서 변성된 가장 단단한 암석 |
| 11 | 흙 (`soil`) | $4.0$ | $0.6$ (약 $31^\circ$) | $-11.0$ | 아니요 | 기반암 위 풍화 토양(`HeroVolume`이 최상부에 배치) |

$K$ 배율은 하천 평형 경사 식에 직접 반영됩니다. 예를 들어 동일한 융기율과 유량에서 단단한 화강암($K = 0.3$) 하천은 무른 셰일($K = 2.0$) 하천보다 $\sqrt{2.0 / 0.3} \approx 2.6$배 가파릅니다.

층서 구조(지질 템플릿)는 **탄산염 탁상지**(석회암이 두꺼운 수평 퇴적층), **습곡충상대**(지층이 물결처럼 휘고 겹쳐 밀려 올라간 산지), **기반암 + 화산호**(화산암 800 m 아래 화강암) 3종이며 판 경계까지의 거리로 배정합니다(`Model.AssignTemplate`). 습곡충상대에서는 파장 15 km(`geology.fold_wavelength_m`), 최대 진폭 1,500 m(`geology.fold_amplitude_m`)의 습곡 변위를 주며 단층 어긋남은 두지 않습니다. 누적 융기(깎인 두께 `exhumation_m`)와 지온 경사(30 °C/km)로 매몰 최고 온도를 구해 변성 등급을 적용한 뒤, 각 층 바닥 고도 `strata_bottom_m`과 암석 번호 `strata_rock`을 확정합니다(`Model.BuildColumns`).

---

### 3.2 2·3단계: 정상상태 지형 솔버와 지형 후처리 (`Hydro/` & `Landscape/`)

2단계 핵심은 `Solver.SolveSteadyState`(`src/Gaia/Landscape/Solver.cs`)입니다. 물길 방향은 현재 고도를 따라 정해지고 새 고도는 물길을 따라 적분되므로, 두 값이 함께 수렴할 때까지 아래 다섯 단계(①~⑤)를 반복합니다.

```text
2단계: 산과 강의 평형 고도 풀기 (SolveSteadyState)
  ① 내륙 웅덩이를 메워 모든 육지 칸에서 바다(또는 유역 출구)까지 내리막 경로 확보 (Priority-Flood)
  ② 칸마다 8방향 이웃 중 가장 가파른 내리막 이웃 하나를 수신 칸으로 선택 (D8 + 히스테리시스 + 고정 칸)
  ③ 상류에서 하류로 내려가며 유량(Q)과 퇴적물 유량(Qs) 누적
  ④ 유량·퇴적물·지층 암석 물성으로 각 칸의 층별 평형 경사 S 계산
  ⑤ 출구(행성 해수면 0 m)에서 상류로 거슬러 올라가며 지층 경계마다 경사를 적분해 새 고도 z 갱신
  → 물길 방향이 바뀐 칸이 0개이고 모든 칸의 고도 변화량이 0.1 m 미만이면 종료, 아니면 ①로 반복
```

반복 상한은 행성 지도 400회(`landscape.max_flow_iterations`), `laptop` 히어로 유역 800회(`profile.hero.max_flow_iterations`)입니다.

#### ① 웅덩이 메우기 (`Hydro/Depressions.cs`)

현재 고도 $z$에 사방이 막힌 웅덩이가 있으면 상류에서 바다까지 물길이 끊깁니다. 출구(바다) 칸들을 우선순위 큐(최소 힙)에 넣고 낮은 칸부터 안쪽으로 확장하며 메우되, 한 칸 안으로 들어갈 때마다 최소 1 mm($\varepsilon = 10^{-3}\text{ m}$, `landscape.fill_epsilon_m`)씩 높이를 올립니다(`Depressions.FillEpsilon`). 예를 들어 둑 높이가 100 m인 웅덩이는 둑 바로 안쪽 칸이 100.001 m, 다음 칸이 100.002 m가 되어 모든 육지 칸에 확실한 내리막 이웃이 생깁니다. 이 채움 고도는 물길 방향을 정할 때만 쓰고 실제 지표 고도는 ⑤단계 적분으로 새로 구합니다.

#### ② 물길 방향 선택과 진동 억제 (`Hydro/Routing.cs`, `Landscape/Solver.cs`)

각 칸 $c$는 이웃 칸 $n$ 가운데 경사 $(z_c - z_n) / d_{cn}$이 가장 큰 이웃 하나를 물이 흘러갈 수신 칸(`receiver`) $r(c)$로 선택합니다(D8 라우팅).

이웃 두 칸의 경사가 비슷할 때 반복마다 물길이 좌우로 뒤집혀 수렴하지 못하는 현상을 막기 위해 두 가지 안정화 장치를 씁니다.
- **히스테리시스(`landscape.hysteresis_eta = 0.02`)**: 새 이웃의 경사가 직전 반복 수신 칸 경사보다 $2\%$를 초과해 가파를 때만 방향을 바꿉니다(예: 기존 경사 0.100이면 새 이웃은 0.102 초과 필요).
- **비탈의 상류 넓이(`Solver.SpreadHillArea`)**: 히어로 유역의 비탈에서는 상류 넓이를 낮은 이웃 모두에게 경사에 비례해 나눠 보내, 이웃 하나의 방향이 바뀔 때 경사가 크게 흔들리지 않게 합니다.
- **고정 칸(`Solver.FreezeAfterFlips = 16`)**: 방향이 16회(`landscape.freeze_after_flips`로 변경 가능) 뒤집힌 칸은 기존 수신 칸이 더 낮아 역류가 생기지 않는 한 방향을 고정합니다. 실행 로그에는 `방향을 묶은 칸` 수로 기록됩니다.

#### ③ 상류 유량과 퇴적물 누적 (`Hydro/Accumulate.cs`)

모든 육지 칸이 수신 칸 하나만 가리키므로 물길은 순환 없는 방향 트리(DAG)를 이룹니다. 출구에서 상류 순으로 정렬한 위상 배열(`order`)을 역순으로 순회하면 산꼭대기부터 바다까지 한 번에 상류 집수 면적 $A_c$, 연간 유량 $Q_c$, 연간 퇴적물 유량 $Q_{s,c}$를 합산할 수 있습니다.

$$Q_c = A_{\text{cell},c} \cdot R_{\text{eff},c} + \sum_{d \in \text{donors}(c)} Q_d$$

- $Q_c$: 칸 $c$를 통과하는 연평균 유량 ($\text{m}^3/\text{yr}$)
- $A_{\text{cell},c}$: 칸 $c$ 자체의 면적 ($\text{m}^2$)
- $R_{\text{eff},c}$: 칸 $c$의 침식용 유효 유출량 ($\text{m/yr}$)
- $\text{donors}(c)$: 칸 $c$를 수신 칸으로 가리키는 직전 상류 이웃 칸 집합

예를 들어 25 m 정사각형 칸 셋이 A → B → C로 이어지고 유효 유출량이 $0.5\text{ m/yr}$이면 한 칸에 내리는 물은 $625\text{ m}^2 \times 0.5\text{ m/yr} = 312.5\text{ m}^3/\text{yr}$이므로 유량은 각각 $312.5$, $625.0$, $937.5\text{ m}^3/\text{yr}$가 됩니다. 퇴적물 유량 $Q_{s,c}$도 칸마다 연간 깎여 나오는 암석 부피($U_c \times A_{\text{cell},c}$)를 상류부터 합산해 구합니다.

#### ④ 하천 경사와 사면 경사를 매끄럽게 결합하는 평형 경사 식 (`Landscape/Solver.cs`)

유량이 큰 골짜기는 하천 침식이 지배하고, 물이 모이지 않는 능선 부근은 토양이 서서히 밀려 내려가는 사면 확산이 지배합니다. 두 영역을 유량 임계값 하나로 나누면 경사가 인위적으로 꺾이므로, 칸마다 하천 경사와 사면 경사를 모두 구해 조화 평균으로 결합합니다(`Solver.LawSlope`).

먼저 해당 칸이 연간 깎여야 하는 목표 침식률 $E_c$에 상류에서 운반되어 온 토사를 재퇴적하는 항(Yuan 2019의 $G$-법칙)을 더합니다.

$$E_c = U_c + G \cdot R_{\text{ref}} \cdot \frac{Q_{s,c}}{Q_c}$$

- $E_c$: 칸 $c$가 연간 깎여야 하는 평형 침식률 ($\text{m/yr}$)
- $U_c$: 칸 $c$의 융기 속도 ($\text{m/yr}$)
- $G$: 퇴적 계수 (무차원, `landscape.deposition_g`). 히어로 유역(`L2`)에서는 $1.0$이며, 행성 지도(`L0`)에서는 대규모 물길 진동을 막기 위해 $0.0$으로 둡니다(`landscape.deposition_g_l0`)
- $R_{\text{ref}} = 0.3\text{ m/yr}$: 기준 유출량 (`climate.runoff_ref_m_per_yr`)
- $Q_{s,c}$, $Q_c$: 상류 누적 퇴적물 유량과 물 유량 ($\text{m}^3/\text{yr}$)

예를 들어 융기와 유출이 균일한 유역에서는 $Q_s / Q = U / R_{\text{eff}}$이므로 $G = 1.0$, $R_{\text{eff}} = 0.5\text{ m/yr}$일 때 $E = U \times (1 + 0.3 / 0.5) = 1.6\,U$가 됩니다.

하천 평형 경사 $S_r$은 스트림 파워 법칙(Stream Power Law)을 따릅니다. 하류로 갈수록 유량이 커져 작은 경사로도 같은 침식률을 달성하므로 강이 오목한 종단 곡선을 그립니다.

$$S_r(c, l) = k_s(c, l) \cdot Q_c^{-\theta}, \qquad k_s(c, l) = k_{\text{ref}} \cdot \left(\frac{E_c}{U_{\text{ref}} \cdot K_l}\right)^{1/n}$$

- $S_r(c, l)$: 칸 $c$의 지층 $l$에서 하천이 $E_c$만큼 침식하는 평형 경사 ($\text{m/m}$, 무차원)
- $k_s(c, l)$: 동일 유량에서의 하천 가파름 계수
- $k_{\text{ref}} = 150$: 기준 암석($K = 1$)이 $U_{\text{ref}}$로 침식될 때의 기준 가파름 (`landscape.k_ref`, $Q$ 단위 $\text{m}^3/\text{yr}$ 기준)
- $U_{\text{ref}} = 10^{-3}\text{ m/yr}$: 기준 융기 속도 (`landscape.u_ref_m_per_yr`, $1\text{ mm/yr}$)
- $K_l$: 지층 $l$ 암석의 침식 계수 배율 (무차원)
- $n = 2$: 경사 지수 (`landscape.slope_exponent_n`, 침식 속도가 경사의 $n$제곱에 비례)
- $\theta = 0.45$: 하천 오목도 지수 (`landscape.theta`, 침식 식 $E = K Q^m S^n$에서 $m = n\theta = 0.9$)

예를 들어 $K_l = 1$, $E_c = 1\text{ mm/yr}$이면 $k_s = 150$이 되어, $Q = 10^6\text{ m}^3/\text{yr}$인 개울은 경사 약 $0.30$, $Q = 10^8\text{ m}^3/\text{yr}$인 본류는 경사 약 $0.038$(1 km당 38 m 상승)로 완만해집니다. 유량이 10배 늘면 경사는 $10^{-0.45} \approx 0.35$배로 줄어듭니다.

사면 확산 경사 $S_h$는 상류 사면이 길어 흘려보낼 토양이 많을수록 가팔라집니다.

$$S_h(c) = \frac{E_c \cdot a_c}{D}$$

- $S_h(c)$: 사면 확산만으로 $E_c$를 배출하는 데 필요한 경사 ($\text{m/m}$)
- $a_c$: 상류 집수 면적 $A_c$를 칸 폭($\sqrt{A_{\text{cell},c}}$)으로 나눈 단위 폭당 집수 길이 ($\text{m}$)
- $D = 0.005\text{ m}^2/\text{yr}$: 사면 확산 계수 (`landscape.hillslope_diffusivity_m2_per_yr`)

예를 들어 상류가 없는 25 m 최상류 칸($a_c = 25\text{ m}$)에서 $E_c = 1\text{ mm/yr}$이면 $S_h = 0.001 \times 25 / 0.005 = 5.0$입니다.

마지막으로 하천 경사와 사면 경사를 조화 평균으로 합치고, 최소 경사 $S_{\min}$과 암석별 임계 경사 $S_{\text{crit}, l}$ 사이로 제한합니다.

$$S(c, l) = \max\!\left(S_{\min},\ \min\!\left(S_{\text{crit}, l},\ \frac{1}{1 / S_r(c, l) + 1 / S_h(c)}\right)\right)$$

- $S(c, l)$: 칸 $c$의 지층 $l$에 적용되는 최종 평형 경사 ($\text{m/m}$)
- $S_{\text{crit}, l}$: 지층 $l$ 암석의 사면 임계 경사 (예: 사암 $0.75$, 셰일 $0.5$)
- $S_{\min} = 10^{-5}$: 최소 경사 (`landscape.s_min`, 100 km당 1 m; 침강 칸 $E_c \le 0$에도 적용)

조화 평균은 두 경사 중 작은 값에 수렴하므로($S_r = 0.3, S_h = 5 \Rightarrow 0.28$), 능선 꼭대기에서는 $S_h$와 $S_{\text{crit}, l}$이 둥근 마루와 급사면을 만들고 골짜기에서는 $S_r$이 자연스럽게 이어받습니다.

#### ⑤ 지층 경계를 따라 구간별로 고도 적분하기 (`Solver.IntegrateCell`)

한 칸에서 상류 칸으로 올라가는 도중 지층 경계면을 통과할 때 단일 암석 경사만 쓰면, 지층 구조와 지표 절벽 위치가 어긋납니다. `Solver.IntegrateCell`은 하류 수신 칸 고도 $z_{r(c)}$에서 출발해 두 칸 사이 수평 거리 $d$를 전진하면서, 지층 바닥 고도 `strata_bottom_m`을 만날 때마다 남은 수평 거리를 새 지층의 평형 경사 $S(c, l)$로 전환해 적분합니다. 예를 들어 수신 칸이 100 m, 수평 거리가 25 m이고 101 m 아래는 무른 층($S = 0.1$), 그 위는 단단한 층($S = 0.6$)이라면 처음 10 m 구간에서 1 m 올라 경계면(101 m)에 닿고 남은 15 m 구간에서 9 m를 더 올라 110 m가 됩니다. 이 층 경계별 적분 덕분에 단단한 암석층이 드러나는 곳마다 급경사 절벽과 하천 천이점(폭포·급류 구간)이 형성됩니다.

#### ⑥ 지각 세기 한계와 3단계 후처리 (`Pipeline.cs`, `Landscape/`, `Hydro/LakeBalance.cs`)

- **지각 세기 한계(`uplift.elevation_limit_m = 5500 m`, `Pipeline.StrengthLimitedUplift`)**: 스트림 파워 식만으로는 산맥 높이에 물리적 상한이 없습니다. 그래서 행성 지도(`L0`)는 솔버를 2회 실행합니다. 1차 풀이에서 평균 지표 고도 $z_{\text{mean}}$을 구한 뒤, 한계 고도 $z_{\text{lim}}$(5,500 m, 백두산의 약 2배)에 가까울수록 $U' = U \cdot (1 - (z_{\text{mean}} / z_{\text{lim}})^p)$ ($p = 4$, `uplift.elevation_limit_power`)로 융기율을 감쇠해 1차 지형을 초기값 삼아 2차 풀이를 수행합니다. 예를 들어 $z_{\text{mean}} = 2,750\text{ m}$에서는 융기를 약 6%, $4,000\text{ m}$에서는 약 28% 줄이며 5,500 m 이상에서는 크라톤 기본 융기($5\text{ m/Myr}$)만 남깁니다.
- **선상지(`Fans.AddFans`, 3단계)**: 유량이 $10^6 \sim 10^9\text{ m}^3/\text{yr}$인 하천 칸 중 하류 수신 칸보다 경사가 4배 이상 급감하는 산지 출구(`fans.slope_drop_ratio = 4.0`)를 꼭짓점으로 잡아, 하류 반경 3 km(`fans.radius_m`) 안에 경사 0.03(`fans.slope`)의 부채꼴 퇴적 원뿔을 얹고 `fan` 및 `not_steady` 플래그를 표시합니다.
- **강가의 평평한 바닥(`ValleyFloor.Apply`, 3단계 맨 앞, 히어로 유역 전용)**: 솔버의 강은 아래로만 깎아 골짜기가 모두 V자입니다. 그래서 강에서 바닥 폭의 절반 안쪽은 경사를 0.01로 두고, 다 푼 지형의 높이를 출구부터 한 번 더 쌓습니다. 폭은 상류 넓이가 클수록 넓고 강이 가파를수록 좁습니다([pipeline.md](pipeline.md) 7.8절).
- **닫힌 분지(`InlandBasins.Find`, 행성 지도 전용)**: 솔버의 첫 풀이에서 바다의 침식이 3,000만 년 안에 닿지 못하고, 들어온 물이 모두 증발하는 땅을 고릅니다. 최종 풀이는 이 땅의 바닥을 바다처럼 물이 끝나는 자리로 둡니다([pipeline.md](pipeline.md) 7.9절).
- **산사태 둑과 상류 충적 평지(`Dams.Apply`, 3단계, 히어로 유역 전용)**: 정상상태 솔버만으로는 물이 고일 웅덩이가 생기지 않습니다. `Dams.Apply`는 가파른 골짜기 사면의 암석 공급량, 산사태 면적 거듭제곱 분포($a^{-2.4}$), 유량 대비 둑 생존 확률, 유지 기간(`persistence_yr = 5000 yr`), 하천 차단 비율(`blocking_fraction = 0.02`) 다섯 항의 곱으로 각 물길 칸의 기대 둑 개수를 계산합니다. 확률적으로 뽑힌 위치에 비탈 경사 0.15의 암석 둑을 세우고, 둑 나이(0~5,000년) 동안 상류 퇴적물이 원래 강바닥 경사의 절반(`fill_slope_ratio = 0.5`) 기울기로 웅덩이를 메우게 합니다. 퇴적물이 다 채우지 못한 젊은 둑 상류에만 산지 호수가 남고, 나머지는 완만한 충적 평지가 됩니다(`dam`, `not_steady` 표시).
- **호수 분지와 얕은 웅덩이 정리(`Hollows.cs`, `Planet/Glaciation.cs`, 3단계)**: 행성 지도(`L0`)에서 `Hollows.AddBasins`는 ① 퇴적이 침강을 따라잡지 못하는 대륙 열곡대(`Hollows.StarvedDepth`)와 ② 빙하기·현재 빙하 범위(`Glaciation.IceCover`, 필드 `glaciated`) 중 노이즈로 고른 3% 영역(최대 깊이 300 m, 큰 강이 1만 년간 메운 토사 두께 차감)에 우묵한 분지를 팝니다. 이후 행성과 히어로 유역 모두에서 `Hollows.FillShallow`가 최대 수심 2 m 미만 또는 면적 1 ha 미만의 얕은 웅덩이를 메웁니다.
- **호수 물수지(`Hydro/LakeBalance.cs`, 3단계)**: 각 분지로 유입되는 유량과 호수 수면 증발량을 비교해 Fill–Spill–Merge 알고리즘을 풉니다. 유입량이 증발량보다 크면 턱 너머 인접 분지로 월류하거나 수면이 합쳐지고, 증발량이 더 큰 건조 지역 분지는 바다로 나가지 못하는 **닫힌 호수**(`lake_closed`)나 수심 2 m 미만의 마른 분지(`LakeState.Dry`)로 남습니다. 후처리가 모두 끝난 뒤 물길과 유량을 다시 계산합니다.
- **아격자 기복 보정(`Relief.SubgridRelief`, 3단계, 행성 지도 전용)**: 약 19.5 km 폭인 `L0` 칸에서 솔버 고도(`z_m`)는 큰 강의 골짜기 바닥 높이입니다. 칸 내부에 숨은 능선과 골짜기의 높이 차인 **아격자 기복**(`relief_m`)을 하천·사면 경사 법칙으로 추정한 뒤, 골짜기 바닥에 기복의 절반(`relief.mean_fraction = 0.5`)을 더해 칸 평균 지표 고도(`z_mean_m`)를 산출합니다.

---

### 3.3 4단계: 수면·땅속·생태·자원 필드 계산 (`Subsurface/`, `Planet/`, `Geology/`)

지표 고도와 물길이 확정되면 솔버 반복 밖에서 땅속 구조와 환경 파생 필드를 한 번에 계산합니다.

1. **호수·강 수면과 카르스트 복류 하천(`Subsurface/Water.cs`, `KarstStreams.cs`)**: 채움 고도가 지표보다 1 mm 초과해 높은 육지 칸(닫힌 호수는 물수지 수면 이하 칸)을 호수(`is_lake`)로, 유량이 $0.3\text{ m}^3/\text{s}$(`rivers.min_discharge_m3_per_s`, 연간 약 947만 $\text{m}^3$) 이상인 칸을 강(`is_river`)으로 판정합니다. 레오폴드·매독 수력 기하학 식($W = 4.0 \cdot Q^{0.5}$, $D = 0.35 \cdot Q^{0.4}$, $Q$ 단위 $\text{m}^3/\text{s}$)으로 강폭과 수심(`river_depth_m`)을 구하고, 강 수면(`water_level_m`)은 지표보다 수심의 0.2배 낮게 둡니다. 히어로 유역에서는 이어서 `KarstStreams.Apply`가 석회암 지대에서 하부 지하수면보다 10 m 넘게 높이 떠 있는 작은 개울을 싱크홀로 흡수시키고 큰 강가 샘으로 다시 솟아나게 합니다(`karst_exchange_m3_per_yr`). 아래층 동굴로 샘까지 배수 경로가 이어지지 않는 싱크홀(`KarstStreams.DrainsToSpring` 거짓)은 복류를 취소하고 유량을 복원해, 개울이 사라지는 자리에는 항상 실제 동굴 통로가 이어지도록 보장합니다.
2. **토양·충적층 두께와 맨 암반(`Subsurface/Soil.cs`)**: 기후로 정한 최대 토양 생성률 $P_0$가 침식률 $E$보다 빠를 때만 $h = h_0 \ln(P_0 / E)$ ($h_0 = 0.5\text{ m}$, 상한 `soil.thickness_cap_m = 3 m`) 두께의 토양이 쌓입니다. 칸과 이웃의 평균 경사가 지표 암석 임계 경사($S_{\text{crit}}$)의 0.9배(`soil.bare_slope_ratio`, 예: 석회암·화강암은 경사 0.72, 약 $36^\circ$) 이상이면 토양 두께를 0 m로 두어 기반암이 드러난 **맨 암반**(`bare_rock`)이 됩니다. 경사 0.02 미만의 완만한 큰 강에는 최대 30 m(`soil.alluvium_max_m`) 두께의 충적층을 배치합니다.
3. **2층 지하수면(`Subsurface/Groundwater.cs`)**: 2차원 편미분방정식 대신 가장 가까운 배수 수체(바다·호수·강 및 지하수면이 닿은 물길)까지의 거리로 Dupuit 물 언덕 높이를 구하는 닫힌 근사식(`Groundwater.WaterTable`)을 씁니다. 한 칸에 두 지하수면을 계산합니다. **상부 지하수면(`water_table_m`)**은 땅을 파 내려갈 때 처음 만나는 포화대 높이이고, **하부 지하수면(`water_table_lower_m`)**은 셰일 같은 난투수층($\log_{10} k \le -15$) 아래 용해성 암석(석회암·대리암)이 큰 강과 직접 연결되어 이루는 낮은 수면(`가장 가까운 큰 수체 수면 + 0.002 × 거리`, `groundwater.karst_gradient`)입니다.
4. **석회암 동굴 층과 통로망(`Subsurface/Caves.cs`, `CaveNetwork.cs`)**: 지표 아래 300 m(`groundwater.max_depth_m`) 이내의 용해성 암석(석회암·대리암) 구간에만 최대 네 층의 동굴 고도를 둡니다. **0층(`cave_level_0_m`)**은 현재 하부 지하수면 높이를 따라가는 수중·반수중 동굴이고, **위층(`cave_level_1_m` ~ `cave_level_3_m`)**은 강이 파기를 쉬던 옛 수위(`가장 가까운 큰 수체 수면 + 층 번호 × 융기 속도 × 30만 년`, `caves.level_period_yr`)에 남은 건조 동굴입니다. 통로는 판이 바위를 누르는 방향(`stress_azimuth_deg`)으로 난 금을 따라갑니다. 회랑을 구울 때는 `CaveNetwork.Build`가 유입량이 큰 싱크홀부터 샘까지 합류하며 굵어지는 나뭇가지형 3D 통로망을 생성하며, 0층 통로는 기울어진 층리면을 따라 지하수면 아래로 오르내리며 동굴 호수를 만들고 완경사 싱크홀 주변에는 그릇 모양의 돌리네(`HeroVolume.DolineDepthAt`)를 팝니다.
5. **바이옴, 광상 가능성, 해양·해안 환경 필드(`Planet/Biomes.cs`, `Geology/Prospects.cs`, `Planet/SeaFields.cs`)**:
   - **바이옴(`biome`)**: 최종 기온과 건조 지수($\text{AI} = P / \text{PET}$)로 육지를 9종 생태계(빙원·툰드라·북방림·온대 활엽수림·초원·관목지·사막·사바나·열대우림)로, 바다를 `0`으로 분류합니다.
   - **광상 가능성(`prospect_lode`, `prospect_placer`, 행성 단계)**: 섭입대 상판 화산호 띠를 따라 군집 형태로 분포하는 구리·금 원래 광맥 가능성(`prospect_lode`, 0~1)과, 상류 광맥에서 침식된 입자가 하류 급감 경사·선상지·충적층에 모이는 사금 가능성(`prospect_placer`, 0~1)을 계산합니다.
   - **해양·해안 환경 필드 6종(`Planet/SeaFields.cs`, 행성 단계)**: 게임 생태계·자원 배치가 바로 읽을 수 있도록 해수면 수온(`sea_temp_c`, 결빙 하한 $-1.8\text{ }^\circ\text{C}$), 해빙(`sea_ice`), 하구 탁수 확산(`river_plume`), 16방향 바다 개방 거리 기반 파랑 노출도(`wave_exposure`), 해저 바닥 재질(`seabed`: 펄·모래·자갈·암반·석회 모래), 해안 지형(`coast_kind`: 모래 해변·자갈 해변·암석 해안·갯벌·흰 모래 해변)을 생성합니다.
   - **해안의 모양 필드 5종(`Planet/CoastForms.cs`, 행성 단계)**: 파도 높이, 절벽·낮은 해안·물에 잠긴 골짜기·피오르·삼각주를 가르는 번호, 절벽의 높이, 만의 깊이, 삼각주의 물길 수를 해안 칸마다 적습니다. 땅의 높이는 바꾸지 않습니다.

---

### 3.4 히어로 유역(`L2`) 찾기와 회랑(`L3`) 3D 굽기 (`Hero/`, `Volume/`, `Bake/`)

#### ① 히어로 유역 자동 선정과 25 m 재계산 (`Hero/Finder.cs`, `Hero/Refine.cs`, `Pipeline.cs`)

행성(`L0`) 생성이 끝나면 `Finder.FindHero`가 위도 55° 이내의 해안 이격 육지 칸(호수, 닫힌 분지 바닥, 마른 땅, 가라앉는 땅, 강이나 기복이 없는 땅 제외)마다 4개 항목 가중합 점수를 매겨 최고점 칸을 히어로 유역 중심으로 선정합니다(`Finder.ScoreWeights`).
- $0.30 \times$ **융기 기울기**: 이웃 칸과의 융기율 차이가 커서 산지와 평지가 함께 나타나는지
- $0.40 \times$ **지표 탄산염 비율**: 골짜기 바닥~능선 고도 범위에 석회암·대리암이 드러나 동굴이 발달할 수 있는지
- $0.15 \times$ **아격자 기복**: 칸 내부 기복(`relief_m`)이 충분히 큰지
- $0.15 \times$ **주변 건조 비율**: 반경 200 km 안 육지 중 강수량이 잠재 증발산보다 적은 칸의 비율

유효 후보가 하나도 없는 극단적 설정(`NoHeroSiteException`)에서만 `gaia all`이 평면 히어로(`Flat.FlatHero`)로 대체하며, 일반 설정 오류는 즉시 중단합니다. `hero.site_lat_lon_deg`에 `[위도, 경도]`를 지정해 원하는 위치를 직접 고를 수도 있고, 이미 만든 행성에 `uv run gaia hero --from <실행 폴더> --set 'hero.site_lat_lon_deg=[8.39, -0.92]'`를 실행해 히어로 유역만 다른 자리로 다시 풀 수도 있습니다.

선정된 중심 칸 위에 $32\text{ km} \times 32\text{ km}$ 접평면 격자(`L2`, 칸 간격 25 m)를 펴고, 구면 대표점 들로네 삼각망 보간(`NodeStencil`, `Refine.SampleL0Fields`)으로 `L0`의 융기율·강수·유출·깎인 두께·지질 템플릿을 매끄럽게 옮겨 옵니다. `L0` 물길 방향 가장자리 5칸을 출구 고도로 고정하고 상류 유역에서 유입되는 초과 유량(`extra_inflow`)을 경계에 주입한 뒤(`Refine.HeroBoundary`), 4배 거친 격자 초기 풀이(`Warmstart.CoarseWarmStart`)를 거쳐 2~4단계를 25 m 해상도로 다시 풉니다.

#### ② 회랑 선택과 3D 재질 볼륨 굽기 (`Bake/Corridor.cs`, `Volume/Sample.cs`)

히어로 유역 안에서 본류와 주요 지류를 따라 후보 직사각형을 탐색해 지표 암석 다양성, 경사 다양성, 동굴, 강, 호수(가장자리 100 m 안쪽 호수 면적 기준), 동굴의 큰 방 6개 항목 점수가 가장 높은 $6\text{ km} \times 1\text{ km}$ **회랑**을 고릅니다(`Corridor.ChooseCorridor`).

먼저 흔들린 대표점의 고도와 수위를 칸 중앙으로 재배치(`NodeResample.SurfaceToCellCenters`)한 뒤, 회랑을 2 m 간격으로 샘플링해 기본 높이맵(`heightmap.bin`, $501 \times 3001$ 표본), 수면(`water.bin`), 회랑 둘레의 25 m 지형과 수면(`surround25.bin`, `surround_water25.bin`), 2층 지하수면(`water_table.bin`, `water_table_lower.bin`), 동굴 입구 거리 맵(`cave_mouth.bin`)을 굽습니다. 25 m 격자가 담지 못하는 50 m 미만의 미세 거칠기는 시각 전용 높이맵 `heightmap_detail.bin`에 별도로 합성하며(`Detail.AddFractalDetail`, 수체 주변 6 m 제외), 동굴 내벽은 등위면 추출로 `caves.glb` 메시에 저장합니다.

마지막으로 `Corridor.BakeStrata`가 `HeroVolume.EvaluateGridCoarse`를 호출해 지표 아래 306 m까지 수평 4 m × 수직 2 m 복셀($1501 \times 251 \times 153$)마다 재질 번호를 기록한 `strata.u8`을 생성합니다.

```text
3D 샘플 판정 규칙 (HeroVolume) 및 strata.u8 바이트 코드: 좌표 (x, y, z)에 무엇이 있는가?
  1. 빈 공간(지표 위, 하천 굴착부, 동굴 통로 내부)이면서 수면 이하 → 물 (코드 254)
     지표 수면은 강·호수 수위, 동굴 내부 수면은 하부 지하수면(water_table_lower_m)
  2. 빈 공간이면서 수면 초과 → 공기 및 건조 동굴 (코드 255)
  3. 땅속이면서 지표 아래 깊이가 토양 두께 미만 → 흙 (코드 11)
  4. 그 아래 충적층 두께 이내 → 충적층 (코드 0)
  5. 그보다 깊은 암반 → 3D 지층 기둥에서 고도 z가 속한 암석 번호 (코드 1~10)
     단면 가독성을 위해 지표 아래 16 m보다 깊은 퇴적층에는 15 m 간격 보기용 층리 줄무늬(어두운 띠 = 암석 코드 + 16)를 함께 기록
```

---

## 4. 네 가지 검증·비교 장치

### 4.1 29개 항목 자동 점수표 (`Metrics/Scorecard.cs`)

행성과 히어로 유역을 생성할 때마다 `Scorecard.Build`가 행성 16개·히어로 13개, 총 29개 지표를 계산해 `planet/scorecard.json`과 `hero/scorecard.json`에 기록합니다. 입력 설정이 만든 결과와 시뮬레이션으로 창발한 결과를 정직하게 구분하기 위해 모든 항목에 네 가지 분류(`kind`)를 붙입니다.

1. **`check` (솔버·격자 품질 검증)**: 솔버 수렴 여부, 모든 칸의 경사가 평형 경사 식과 1% 이내로 일치하는지(`law_consistency`), 강줄기가 격자 축을 편들지 않는지(`grid_alignment < 1.3`)를 검사합니다. 미달 시 `pass: false`로 불합격 처리됩니다(행성 4개, 히어로 3개).
2. **`self` (코드 무결성 자기 검사)**: 역류 칸 수(`0`), 물·퇴적물 수지 오차($10^{-6}$ 이하), 동굴이 용해성 암석 안에 놓인 비율(100%), 지하수면 규칙 위반(`0`), 하천의 바다·닫힌 호수·출구 도달률(100%), 솔버 암석과 노출 암석의 일치율(100%)입니다. 어기면 코드 결함을 뜻하며, 통과하더라도 지구 유사성의 근거로는 쓰지 않습니다(행성 7개, 히어로 7개).
3. **`forced` (입력 반영 지표)**: 대륙·해양 고도 쌍봉 분포(`planet.hypsometry_bimodal`)나 바다 면적 비율(`planet.ocean_fraction`)처럼 입력 매개변수와 고정 공식이 거의 결정하는 지표입니다. 설정이 의도대로 들어갔는지 확인하는 용도입니다.
4. **`emergent` (창발 지표)**: 수식에 직접 넣지 않았으나 시뮬레이션 결과로 나타난 지표입니다(예: 유역 면적과 본류 길이의 거듭제곱 지수인 Hack 지수 `hack_exponent`, $L \propto A^h$). 다만 Hack 지수는 순수 노이즈 지형(`fbm` 약 $0.51$)과 Gaia(약 $0.52$) 모두 지구 범위($0.49 \sim 0.60$)에 들어오므로 단독 근거로 과장하지 않고 참고값으로만 보고합니다.

### 4.2 실제 지구 데이터 7종과의 정량 비교 (`src/gaia_studio/earth.py`, `configs/reference/earth.json`)

점수표만으로는 생성된 분포 곡선이 실제 지구 관측치와 얼마나 겹치는지 한눈에 보기 어렵습니다. 스튜디오의 **'진짜 지구와 비교'** 탭은 7종의 실제 지구 데이터를 생성기와 동일한 칸 크기·구간 경계(`earthstats.py`)로 집계해 20개 지표에서 직접 비교합니다.

- **지구 기준 파일(`configs/reference/earth.json`, 43 kB)**: 약 4.5 GB에 달하는 원자료(ETOPO 2022 전 지구 고도, CHELSA 강수량, Global Aridity 건조 지수·잠재 증발산, RiverATLAS 하천망 847만 구간, OCTOPUS $^{10}\text{Be}$ 유역 침식률 5,673곳, Copernicus GLO-90 파일럿 유역 40곳, AfriSAR 숲·지형)를 `uv run gaia earth-ref`(`earthref.py`)로 한 번 읽어 분포·곡선·집계표만 추출해 저장소에 커밋해 둔 파일입니다. 덕분에 대용량 원자료를 내려받지 않은 환경에서도 비교 탭이 즉시 동작합니다.
- **채점 방식**: 각 지표를 점수표와 마찬가지로 `emergent`, `forced`, `none`(생성기에 아직 없는 요소)으로 나누고, 분포 겹침 면적이나 배수 비율($2^{-|\log_2(\text{생성}/\text{지구})|}$)로 0~100점 유사도를 매깁니다. 전체 대표 점수는 **`emergent` 지표들의 평균만으로** 산출합니다.

### 4.3 기존 지형 생성법 10종 비교(`Compare/`)와 3D 노이즈 비교본(`NoiseWorld/`)

- **평면 11종 방법 비교(`gaia compare`, `src/Gaia/Compare/`)**: 동일한 평면 격자·시드·지표 계산기 위에서 기존 절차적 지형 생성 기법 10종(`fbm`, `ridged`, `warped`, `hydraulic`, 시간 적분 `stream_power`, 실제 SRTM 타일 `quilting` 등)과 Gaia 평면 히어로를 나란히 실행합니다. '직접 돌려 보기' 3번의 $64 \times 64$ 격자(칸 간격 50 m, 시드 0) 주요 결과는 아래와 같습니다.

| 방법 ID | 방식 분류 | 생성 시간 | 기복 (m) | 웅덩이 비율 (%) | 하천 밀도 ($\text{km/km}^2$) | 오목도 $\theta$ |
|---|---|---:|---:|---:|---:|---:|
| `fbm` | 기본 다중 옥타브 프랙탈 노이즈 | 0.005~0.007초 | 1,500 | 18.5% | 0.695 | 0.419 |
| `warped` | 도메인 왜곡 노이즈 | 0.001~0.003초 | 1,500 | 11.2% | 0.596 | -0.283 |
| `hydraulic` | 빗방울 입자 수력 침식 | 약 0.010초 | 1,315 | 7.42% | 0.504 | -0.183 |
| `stream_power` | 시간 적분 하천 침식 (250걸음) | 0.11~0.12초 | 655 | 0.195% | 0.925 | 1.24 |
| **`gaia`** | **정상상태 솔버 + 3D 지층 (Gaia)** | **0.06~0.08초** | **2,023** | **0%** | **0.715** | **0.382** |

  표를 읽을 때는 지표 성격을 구분해야 합니다. 노이즈 계열과 입자 침식은 지형의 $7 \sim 18\%$가 출구 없는 웅덩이로 남는 반면 `gaia`는 출구에서 상류로 적분하므로 웅덩이가 $0\%$입니다(물길 연속성 기능 확인). 오목도 $\theta$는 입력 법칙이 반영되는 `forced` 지표이고, 노이즈 계열의 기복 1,500 m는 목표 기복(`grid.relief_m`)으로 정규화한 값입니다. 또한 `stream_power`는 단일 암석 지표면만 계산하지만 `gaia`는 같은 실행에서 3D 지층·지하수면·동굴 층까지 함께 생성합니다.

- **전 행성 3D 노이즈 비교본(`gaia noise`, `src/Gaia/NoiseWorld/`, `configs/noise/default.toml`)**: 평면 통계 비교를 넘어 Godot 3D 화면에서 직접 걸어 보며 차이를 확인할 수 있도록, Gaia와 동일한 행성 반지름·프로필·시드 조건에서 물리 계산 없이 순수 노이즈 수식만으로 행성·히어로·회랑·지구본을 구워 내는 대조군 생성기입니다. 강이 오르막을 거슬러 끊기거나 비석회암 기반암 한가운데에 노이즈 동굴이 뚫리는 모습을 Gaia 결과와 같은 조작 화면에서 1:1로 대조할 수 있습니다([docs/noise_world.md](noise_world.md)).

---

## 5. 결정론적 재현성과 수치 일관성 장치

이 코드베이스는 **"시드와 설정이 같으면 언제 실행하든, CPU 스레드를 몇 개 쓰든 동일한 지형이 나온다"**는 원칙을 지킵니다.

1. **상태 없는 정수 해시(`Core/Hashing.cs`)**: `System.Random`이나 상태를 공유하는 난수 객체를 일절 쓰지 않습니다. `Hashing.Hash3`가 `(칸 번호, 시드, 스트림 번호)` 정수 세 개를 SplitMix64로 섞어 64비트 해시를 만들고, `Hashing.HashUnit`이 이를 $[0, 1)$ 실수로 변환합니다. 기능마다 고유 스트림 번호(예: 노드 흔들기 `101`·`102`, 판 씨앗 `301`)를 분리해 두어, 한 단계에서 난수 호출이 늘어나도 다른 단계의 지형은 전혀 바뀌지 않습니다.
2. **연산 순서를 고정한 수치 커널(`Numerics/`, `Core/Parallelism.cs`)**: 부동소수점 덧셈은 합산 순서만 바뀌어도 마지막 비트가 달라지고, 이 미세한 차이가 D8 물길 방향을 바꿔 하류 산맥 모양을 바꿀 수 있습니다. 그래서 `NpReduce.Sum`은 `numpy`와 동일한 이진 분할 짝지어 더하기(Pairwise summation)를 수행하고, `LinAlg.cs`는 FMA(곱셈-덧셈 융합) 명령을 배제해 연산 순서를 고정합니다. 병렬화는 칸 간 독립 계산이나 위상 레벨별 독립 계산(`Parallelism.For`, `ForLevels`)에만 적용합니다. 다만 초월함수(`exp`, `log`, `sin` 등)의 마지막 비트는 운영체제 수학 라이브러리(`libm`)에 의존하므로 바이트 단위 일치는 동일 OS·CPU 아키텍처 안에서 보장됩니다.
3. **골든 파일 대조 테스트와 출력 해시 회귀 테스트(`tests/golden/data/`, `tests/Gaia.Tests/`)**: 초기 Python 기준 구현이 생성한 단위 모듈 입출력 정답(`.npz` 골든 파일)과 현재 C# 결과를 비트 단위로 대조합니다(`tests/Gaia.Tests/Compare.cs`). 또한 `RunDigestTests`가 `tiny` 프로필·시드 0 전체 실행 산출물 133개 파일의 SHA-256 해시를 `tests/fixtures/run_digest_tiny_seed0.json`과 비교해, 의도하지 않은 1바이트 변경도 즉시 잡아냅니다(기준 해시는 macOS arm64에서 생성되어 다른 OS에서는 해시 대조만 건너뜁니다).

---

## 6. Godot 3D 뷰어와 웹 스튜디오 작동 방식

### 6.1 Godot 4.7.2 .NET 3D 뷰어 (`engine/`)

`engine/` 프로젝트는 `src/Gaia` 라이브러리를 직접 참조합니다. 시작 화면(`scenes/start.tscn`, `Scripts/StartMenu.cs`)에서 **'행성 만들기'** 또는 **'노이즈 비교본'** 버튼을 누르면 각각 `Runs.All`과 `NoiseRuns.All`을 백그라운드에서 호출해 생성부터 베이킹까지 마친 뒤 바로 3D 장면을 엽니다. CLI나 스튜디오가 미리 구워 둔 실행 폴더도 그대로 불러옵니다.

- **회랑 장면(`scenes/main.tscn`, `Scripts/Main.cs`)**: `<실행>/corridor/` 폴더에서 2 m 높이맵(`heightmap.bin`, 프랙탈 디테일 `heightmap_detail.bin`), 주변 25 m 지형과 수면(`surround25.bin`, `surround_water25.bin`), 수면(`water.bin`), 2층 지하수면(`water_table.bin`, `water_table_lower.bin`), 동굴 메시(`caves.glb`), 3D 재질 볼륨(`strata.u8`, `strata_top.bin`)을 읽어 렌더링합니다(`Scripts/BakedLayers.cs`).
  - **청크 분할과 거리별 LOD**: `HeightmapTerrain.cs`와 `HeightmapLoader.BuildChunkArrays`가 높이맵을 64 × 64칸 청크로 나누어 화면 밖 청크를 컬링하고, 먼 청크는 단순화된 삼각형 격자(LOD)로 그리며 청크 경계 틈은 가장자리 스커트(치마) 벽으로 메워 프레임 속도를 유지합니다.
  - **동굴 보행 진입**: `CaveCollision.cs`가 동굴 메시를 128 m 구간별 충돌체로 구성하고, `HeightmapLoader.BuildHoleSet`이 동굴 입구·싱크홀 위치(`cave_mouth.bin < 0`)의 지표 충돌면에 구멍을 뚫어 걷기 모드에서 땅속 동굴로 직접 걸어 들어갈 수 있습니다.
  - **단면 칼(`X` 키)**: 카메라 앞 수직 절단면을 기준으로 지형·수면·동굴 앞쪽을 잘라 내고(`shaders/cross_section.gdshader`), 잘린 단면 위에 `strata.u8` 3D 텍스처의 지층 색상과 두 지하수면 경계선을 실시간으로 그립니다(`shaders/strata_section.gdshader`).
- **지구본 장면(`scenes/globe.tscn`, `Scripts/GlobeMain.cs`)**: `<실행>/globe/globe.json` 매니페스트와 14개 레이어 `.bin` 파일(고도, 칸 안 기복, 판, 판 경계, 지각 종류, 융기 속도, 해양저 나이, 연평균 기온, 연강수량, 강 유량, 지표 암석, 바이옴, 지질 템플릿, 동굴), 강·호수·작은 화산섬 오버레이(`rivers.bin`, `lakes.bin`, `islets.bin`), 꼭짓점 고도(`corners_elevation_m.bin`)를 읽어 구체로 시각화합니다. 레이어를 전환하며 값과 설명을 확인하고 주황색 핀으로 표시된 히어로 유역 위치를 살펴본 뒤 `M` 키로 회랑 장면과 오갈 수 있습니다([engine/GLOBE.md](../engine/GLOBE.md)).

### 6.2 Python 웹 스튜디오 (`src/gaia_studio/`)

`uv run gaia studio`를 실행하면 Python 표준 라이브러리(`http.server`) 기반의 로컬 웹 서버(`127.0.0.1:8765`)가 열립니다(`server.py`).
- **설정 파일 주석 기반 UI 자동 생성(`params.py`)**: `configs/planets/*.toml`의 매개변수와 같은 줄 끝의 `#` 주석을 파싱해 입력 폼과 한국어 도움말을 자동으로 구성합니다(`params.read_comments`).
- **실시간 실행·진행률 추적(`jobs.py`, `progress.py`)**: 브라우저에서 실행을 시작하면 `jobs.py`가 C# CLI를 하위 프로세스로 호출하고, `progress.py`가 `[1단계]`, `[2단계] 솔버 끝`, `[히어로]` 등 표준 출력 로그 줄을 실시간 파싱해 진행률 막대와 수렴 경고를 갱신합니다.
- **지도 탐색, 실제 지구 비교, 방법 비교(`views.py`, `labels.py`, `earth.py`, `compare_api.py`)**: 묶음의 `.npy` 필드를 웹 캔버스 지도로 변환해 마우스 위치 값 조회와 칸별 전체 필드 검사를 지원하고(`views.py`, `labels.py`), **'진짜 지구와 비교'** 탭에서 `configs/reference/earth.json` 대비 20개 지표 유사도와 분포 차트를 계산해 보여 주며(`earth.py`), 상단 **'방법 비교'** 화면에서 11종 생성 기법의 지표 표와 단계별 연산 과정을 나란히 시각화합니다(`compare_api.py`).

---

## 막혔을 때

| 증상 · 오류 메시지 | 원인 | 해결 방법 |
|---|---|---|
| `compare list --set try` 실행 시 `비교 결과가 없습니다: …/out/compare/try (먼저 gaia compare run)` 출력 | `out/compare/try/` 폴더에 비교 결과(`compare.json`)가 아직 생성되지 않음 | '직접 돌려 보기' 3번의 `uv run gaia compare run … --out out/compare/try`를 먼저 실행하거나, 다른 경로에 생성했다면 `--set`에 해당 폴더 경로를 지정합니다 |
| `gaia all` 실행이 1분 이상 걸림 | `--profile`을 생략하면 기본값인 `laptop`(면당 512칸, 약 157만 칸)으로 실행되며 `lab`은 면당 1,024칸(약 629만 칸)을 계산함 | 빠른 동작 확인에는 `--profile tiny`(약 2초)를 붙입니다. `laptop` 프로필은 약 50~90초가 걸리며 최대 약 3.4 GB 메모리를 사용합니다 |
| 설정 파일(`earth.toml`) 주석을 두 줄로 나누어 적었더니 스튜디오 도움말에 둘째 줄이 표시되지 않음 | `gaia_studio/params.py`의 `read_comments`는 키와 같은 줄 끝의 `#` 주석을 해당 키의 도움말로 읽고, 단독 주석 줄은 줄 끝 주석이 없는 **다음 키**의 도움말로 해석함 | 매개변수 도움말은 반드시 해당 키와 같은 줄 끝에 한 줄로 적고, 긴 배경 설명은 [docs/pipeline.md](pipeline.md)에 작성합니다 |
| 스튜디오 '진짜 지구와 비교' 탭을 직접 다시 만들려고 `gaia earth-ref`를 실행했더니 패키지·데이터 오류가 남 | 저장소에는 이미 `configs/reference/earth.json`이 커밋되어 있어 일반 사용 시에는 재실행할 필요가 없으며, 재생성에는 `data` 의존성 그룹과 원자료(`data/pilot/` 등)가 필요함 | 기준 파일만 쓰려면 별도 명령 없이 스튜디오를 바로 실행합니다. 기준 파일을 새로 만들 때만 `uv sync --inexact --group data` 설치 및 파일럿 데이터 다운로드([data/README.md](../data/README.md)) 후 실행합니다 |

---

## 더 볼 곳

- **프로젝트 배경과 실제 실행 수치 요약**: [docs/brief.md](brief.md)
- **단계별 수식·입출력 명세·파일 형식·점수표 항목**: [docs/pipeline.md](pipeline.md)
- **웹 스튜디오 화면 구성과 '진짜 지구와 비교' 안내**: [docs/studio.md](studio.md), [configs/reference/README.md](../configs/reference/README.md)
- **기존 기법 10종 비교 및 3D 노이즈 비교본 상세**: [docs/compare.md](compare.md), [docs/noise_world.md](noise_world.md)
- **Godot 3D 회랑 뷰어와 지구본 뷰어 조작법**: [engine/README.md](../engine/README.md), [engine/GLOBE.md](../engine/GLOBE.md)
- **용어집과 문서 작성 기준**: [docs/glossary.md](glossary.md), [Humanize.md](../Humanize.md)
