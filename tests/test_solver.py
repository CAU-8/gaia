"""정상상태 솔버 검사 (docs/pipeline.md 7.1, 가이드 4장 '확인하기'): C# 결과의 진단값과 필드.

수렴·반복 기록·고정 칸·경사·법칙 일관성·퇴적물 수지와 결정성을 봅니다. 손으로 만든 섬·띠 입력의
해석해 비교는 포팅 때 golden 으로 맞춘 C# 코드가 기준입니다.
"""

import numpy as np
import pytest


@pytest.fixture(params=["planet", "hero", "flat_hero"])
def bundle(request):
    return request.getfixturevalue(request.param)


def test_solver_converged_with_history(bundle, request):
    s = bundle.diag["solver"]
    assert s["converged"] is True
    assert len(s["history"]) == s["iterations"] > 0
    assert s["final_n_changed"] == 0
    # 고정 칸(물길 방향이 오락가락해 묶어 둔 칸)은 드뭅니다. 행성에서 고른 히어로 유역만 다릅니다.
    # 완만한 땅에서는 이웃 칸의 경사가 비슷해 더 많이 묶입니다(docs/pipeline.md 14장).
    most = 0.5 if request.node.callspec.id == "hero" else 0.01
    assert 0 <= s["n_frozen"] < bundle.graph.n_cells * most


def test_steady_fields(bundle, request):
    assert (bundle["slope"] >= 0).all()
    for k in ("k_s", "s_crit", "slope", "z_m"):
        assert np.isfinite(bundle[k]).all(), k
    assert (bundle["k_s"] >= 0).all() and (bundle["s_crit"] > 0).all()  # 강이 아닌 칸의 k_s 는 0
    # 정상상태가 아닌 칸은 선상지, 산사태 둑, 흙이 메운 칸, 낮춘 칸과, 그 칸으로 흘러드는 칸,
    # 물길이나 지나는 물·흙의 양이 바뀐 칸, 골짜기 바닥(7.8)에 걸친 칸, 바다로 물이 나가지 못하는
    # 분지(7.9)의 칸뿐입니다. 골짜기 바닥의 넓이는 히어로 유역을 지나는 강의 크기를 따라가므로
    # 빼고 셉니다. tiny 시드 0 은 큰 강 위에 놓여 폭 2.6 km 의 바닥이 유역의 절반을 덮습니다.
    # 빙하기에 얼음이 덮였던 칸(7.10)도 얼음이 깎아 강의 정상상태가 아니므로 빼고 셉니다.
    # 거기서 물이 흘러가는 아래쪽 칸도 지나는 흙의 양이 바뀌므로 함께 뺍니다.
    level = request.node.callspec.id
    floor = bundle.diag["stages"].get("valley_floor") or {}
    left = bundle["not_steady"].copy()
    if (bundle.diag["stages"].get("glacial_valleys") or {}).get("applied"):
        iced = bundle["glaciated"] > 0
        n_iced = -1
        while iced.sum() != n_iced:
            n_iced = iced.sum()
            iced[bundle["receiver"][iced]] = True
        left &= ~iced
    rest = left.mean() - floor.get("n_floor_cells", 0) / bundle.graph.n_cells
    assert rest < {"planet": 0.2, "hero": 0.2, "flat_hero": 0.15}[level]


@pytest.mark.parametrize("level", ["planet", "hero"])
def test_law_and_budgets_pass(request, level):
    b = request.getfixturevalue(level)
    card = b.diag["scorecard"]
    for name in ("law_consistency", "water_budget", "sediment_budget", "solver_converged"):
        e = card[f"{level}.{name}"]
        assert e["pass"] in (True, None), (name, e)


def test_flat_hero_deterministic(csharp_cli, flat_hero, tmp_path):
    csharp_cli("hero", "--flat", "--profile", "tiny", "--seed", "3", "--out", tmp_path)
    from bundles import load_bundle

    again = load_bundle(tmp_path / "hero")
    for k in ("z_m", "receiver", "discharge_m3_per_yr", "water_table_m"):
        assert np.array_equal(again[k], flat_hero[k], equal_nan=True), k
    assert again.diag["solver"]["iterations"] == flat_hero.diag["solver"]["iterations"]
