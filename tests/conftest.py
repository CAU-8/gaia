"""공통 고정물: C# 콘솔을 한 번 빌드하고, 시험이 같이 쓰는 tiny 실행을 세션마다 한 번 돌립니다.

| 고정물 | 명령 | 쓰는 곳 |
|---|---|---|
| tiny_run | all --profile tiny --seed 0 | 행성·히어로·회랑·지구본 대부분 |
| tiny_planet_again | planet --profile tiny --seed 0 (다른 폴더) | 결정성 |
| flat_run | hero --flat --profile tiny --seed 3 → bake | 평면 히어로 |
| cave_run | hero --flat (강 문턱·n 을 낮춤) → bake | 동굴·선상지 호수가 꼭 생기는 회랑 |
| karst_hero | planet --profile tiny --seed 20 → hero --from | 아래층 동굴이 있는 히어로 유역 |
| fold_run | planet --profile tiny --seed 2 → hero --from | 습곡충상대에 놓인 히어로 유역 |
| no_detail_run | bake --set detail.fractal_gain=0 | 프랙탈 디테일을 끈 굽기 |

dotnet 이 없으면 C# 결과를 쓰는 시험은 모두 건너뜁니다 (.NET 10 SDK 필요).
"""

import shutil
from pathlib import Path

import pytest
from bundles import Bundle, build_cli, load_bundle, run_cli

# tests/test_engine.py 와 같은 까닭: 선상지 호수와 동굴이 생기는 조건을 고정합니다 (강 문턱을 작은
# 영역에 맞추고 n = 1 로 산지 앞 경사 차이를 키움). 빙하는 동굴이 열리는 비탈을 깎으므로 끕니다.
CAVE_OVERRIDES = (
    "landscape.slope_exponent_n=1.0",
    "rivers.min_discharge_m3_per_s=0.02",
    "glacial_valleys.enabled=false",
)

# 엔진 시험은 걸어서 들어갈 수 있는 동굴 입구가 회랑에 있어야 합니다.
# 이 작은 회랑에는 입구가 몇 곳뿐이라 시드마다 다릅니다. 시드 0~47 가운데 시드 9 는 입구가
# 가장 많은 축이고(4곳), 걸어 들어갈 수 있고, 틈 동굴도 있습니다(2026-12-23).
CAVE_SEED = "9"

# 행성에서 고른 히어로 유역에 아래층 동굴이 있는 tiny 시드.
# tiny 시드 0~70 가운데 열 개의 히어로 유역에만 아래층 동굴이 있고, 20 이 가장 넓습니다
# (3,297칸, 2026-12-23). C# 테스트 HeroVolumeCentersTests 의 KarstSeed 도 이 시드입니다.
# 히어로 자리는 석회암이 드러난 대륙 안쪽의 칸 하나로 정해 둡니다(위도, 경도 [°]).
KARST_SEED = "20"
KARST_SITE = "hero.site_lat_lon_deg=[11.67, 13.30]"

# 습곡충상대(지층이 휘고 밀려 겹친 띠)에 놓인 히어로 유역. C# 테스트의 FoldSeed 도 이 자리입니다.
FOLD_SEED = "2"
FOLD_SITE = "hero.site_lat_lon_deg=[10.12, 25.03]"


@pytest.fixture(scope="session")
def csharp_cli():
    """C# 콘솔을 (바뀐 것만) 빌드합니다."""
    if shutil.which("dotnet") is None:
        pytest.skip("dotnet 이 없습니다 (.NET 10 SDK 필요)")
    build_cli()
    return run_cli


@pytest.fixture(scope="session")
def tiny_run(csharp_cli, tmp_path_factory) -> Path:
    run = tmp_path_factory.mktemp("tiny") / "run"
    proc = csharp_cli("all", "--profile", "tiny", "--seed", "0", "--out", run)
    assert "[전체] 끝" in proc.stdout
    return run


@pytest.fixture(scope="session")
def planet(tiny_run) -> Bundle:
    return load_bundle(tiny_run / "planet")


@pytest.fixture(scope="session")
def hero(tiny_run) -> Bundle:
    return load_bundle(tiny_run / "hero")


@pytest.fixture(scope="session")
def tiny_planet_again(csharp_cli, tmp_path_factory) -> Bundle:
    run = tmp_path_factory.mktemp("tiny_again")
    csharp_cli("planet", "--profile", "tiny", "--seed", "0", "--out", run)
    return load_bundle(run / "planet")


@pytest.fixture(scope="session")
def flat_run(csharp_cli, tmp_path_factory) -> Path:
    run = tmp_path_factory.mktemp("flat") / "run"
    csharp_cli("hero", "--flat", "--profile", "tiny", "--seed", "3", "--out", run)
    csharp_cli("bake", "--hero", run / "hero")
    return run


@pytest.fixture(scope="session")
def flat_hero(flat_run) -> Bundle:
    return load_bundle(flat_run / "hero")


@pytest.fixture(scope="session")
def cave_run(csharp_cli, tmp_path_factory) -> Path:
    run = tmp_path_factory.mktemp("caves") / "run"
    sets = [a for kv in CAVE_OVERRIDES for a in ("--set", kv)]
    csharp_cli("hero", "--flat", "--profile", "tiny", "--seed", CAVE_SEED, "--out", run, *sets)
    # tiny 프로필은 회랑을 8 m 간격으로 굽습니다.
    # 동굴 통로는 지름 6 m 라 그 간격으로는 메시에 남지 않습니다.
    # 동굴을 보는 시험이 쓰는 실행이므로 laptop 프로필과 같은 간격으로 굽습니다
    # (땅 2 m, 동굴 1.25 m).
    csharp_cli("bake", "--hero", run / "hero", "--set", "profile.corridor.voxel_m=2.0",
               "--set", "profile.corridor.cave_voxel_m=1.25")  # fmt: skip
    return run


@pytest.fixture(scope="session")
def cave_hero(cave_run) -> Bundle:
    return load_bundle(cave_run / "hero")


@pytest.fixture(scope="session")
def karst_hero(csharp_cli, tmp_path_factory) -> Bundle:
    run = tmp_path_factory.mktemp("karst") / "run"
    csharp_cli("planet", "--profile", "tiny", "--seed", KARST_SEED, "--out", run)
    csharp_cli("hero", "--from", run, "--out", run, "--set", KARST_SITE)
    return load_bundle(run / "hero")


@pytest.fixture(scope="session")
def fold_run(csharp_cli, tmp_path_factory) -> Path:
    run = tmp_path_factory.mktemp("fold") / "run"
    csharp_cli("planet", "--profile", "tiny", "--seed", FOLD_SEED, "--out", run)
    csharp_cli("hero", "--from", run, "--out", run, "--set", FOLD_SITE)
    return run


@pytest.fixture(scope="session")
def no_detail_run(csharp_cli, cave_run, tmp_path_factory) -> Path:
    out = tmp_path_factory.mktemp("no_detail") / "corridor"
    csharp_cli(
        "bake", "--hero", cave_run / "hero", "--out", out, "--no-globe",
        "--set", "detail.fractal_gain=0",
    )  # fmt: skip
    return out
