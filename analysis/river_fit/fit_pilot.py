"""진짜 강 유역 40곳에서 오목도 θ 와 강의 가파름 k_s 를 잽니다 (설계도 6장).

왜 필요한가: 생성기의 강 경사는 S = k_s·Q^(−θ) 로 정합니다. θ(0.45)와 k_s(융기 1 mm/yr 에서 150)는 논문의 값이라,
진짜 강이 같은 값을 따르는지 재어 보아야 합니다.

방법:
1. GLO-90 높이(약 90 m 격자)에서 웅덩이를 메우고 칸마다 가장 가파른 이웃으로 물을 보내 상류 면적을 셉니다.
2. 유출은 CHELSA 강수와 Global Aridity 의 잠재 증발산에 생성기와 같은 Budyko 식을 써서 구하고, 물의 양 Q = 상류 면적 × 유출로 둡니다.
3. θ 를 0.10~0.90 에서 바꾸며 유역 안의 강들이 높이–χ 그래프에서 한 줄로 모이는 정도를 재고, 가장 잘 모이는 θ 를 고릅니다
   (Mudd 외 2018 의 흩어짐 지표).
4. θ = 0.45 로 두고 k_s 를 재어, 우주선 동위원소로 잰 깎이는 속도(OCTOPUS)와 견줍니다: k_s = k_ref·(E ÷ 1 mm/yr)^a.

돌리기: uv run --group data --group analysis python analysis/river_fit/fit_pilot.py [결과.json]
"""

from __future__ import annotations

import csv
import heapq
import json
import sys
from pathlib import Path

import numpy as np
import rasterio
from numba import njit
from rasterio.features import geometry_mask
from rasterio.merge import merge
from rasterio.windows import from_bounds

from gaia_studio import earthref as er

R_EARTH = 6.371e6
A_MIN_M2 = 2.0e6  # 이보다 작은 자리는 비탈로 보고 뺌
THETAS = np.round(np.arange(0.10, 0.901, 0.025), 3)
THETA_USED = 0.45


def priority_flood(
    z: np.ndarray, dx: float, dy: float
) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """(메운 높이, 받는 칸, 낮은 칸이 먼저인 순서). 땅의 가장자리에서 물이 빠집니다."""
    ny, nx = z.shape
    ok = np.isfinite(z)
    filled = np.where(ok, z, np.nan)
    recv = np.full(z.size, -1, dtype=np.int64)
    seen = ~ok
    pad = np.pad(ok, 1)
    edge = ok & ~(pad[:-2, 1:-1] & pad[2:, 1:-1] & pad[1:-1, :-2] & pad[1:-1, 2:])
    heap = [(float(z[j, i]), int(j) * nx + int(i)) for j, i in zip(*np.nonzero(edge), strict=True)]
    heapq.heapify(heap)
    for _, c in heap:
        seen[c // nx, c % nx] = True
    order = []
    while heap:
        h, c = heapq.heappop(heap)
        order.append(c)
        j, i = divmod(c, nx)
        for dj in (-1, 0, 1):
            for di in (-1, 0, 1):
                jj, ii = j + dj, i + di
                if 0 <= jj < ny and 0 <= ii < nx and not seen[jj, ii]:
                    seen[jj, ii] = True
                    filled[jj, ii] = max(z[jj, ii], h)
                    recv[jj * nx + ii] = c
                    heapq.heappush(heap, (float(filled[jj, ii]), jj * nx + ii))
    # 메우지 않은 칸은 가장 가파른 이웃으로, 메운 평지는 물이 넘어 들어온 쪽으로 보냅니다.
    best = np.zeros(z.shape)
    for dj, di in ((0, 1), (1, 0), (1, 1), (1, -1), (0, -1), (-1, 0), (-1, -1), (-1, 1)):
        d = np.hypot(di * dx, dj * dy)
        nb = np.full(z.shape, np.nan)
        s1 = (slice(max(-dj, 0), ny - max(dj, 0)), slice(max(-di, 0), nx - max(di, 0)))
        s2 = (slice(max(dj, 0), ny - max(-dj, 0)), slice(max(di, 0), nx - max(-di, 0)))
        nb[s1] = filled[s2]
        s = (filled - nb) / d
        take = np.isfinite(s) & (s > best) & ~edge
        jj, ii = np.nonzero(take)
        recv[jj * nx + ii] = (jj + dj) * nx + ii + di
        best = np.where(take, s, best)
    return filled, recv, np.array(order, dtype=np.int64)


@njit(cache=True)
def accumulate(order, recv, cell):
    area = np.full(recv.size, cell)
    for k in range(order.size - 1, -1, -1):
        c = order[k]
        if recv[c] >= 0:
            area[recv[c]] += area[c]
    return area


@njit(cache=True)
def chi_of(order, recv, q, step, keep, root, theta):
    chi = np.full(recv.size, np.nan)
    for c in order:
        if not keep[c]:
            continue
        r = recv[c]
        if c == root:
            chi[c] = 0.0
        elif r >= 0 and np.isfinite(chi[r]):
            chi[c] = chi[r] + step[c] * 0.5 * (q[c] ** (-theta) + q[r] ** (-theta))
    return chi


def disorder(z: np.ndarray, chi: np.ndarray) -> float:
    """높이 순으로 늘어놓았을 때 χ 가 되돌아가는 정도. 모든 강이 한 줄이면 0 입니다."""
    s = np.argsort(z, kind="stable")
    c = chi[s]
    span = c.max() - c.min()
    return float((np.abs(np.diff(c)).sum() - span) / span)


def budyko(p: float, pet: float) -> float:
    a = pet / p
    return p - p * np.sqrt(a * np.tanh(1.0 / a) * (1.0 - np.exp(-a)))


def mean_at(path: str, bounds: tuple, nodata: float, scale: float) -> float:
    with rasterio.open(path) as src:
        w = from_bounds(*bounds, src.transform).round_offsets().round_lengths()
        a = src.read(1, window=w).astype(float)
    a[a == nodata] = np.nan
    return float(np.nanmean(a) * scale)


def basin(prow: dict, geom) -> dict | None:
    srcs = [rasterio.open(er.GLO90 / f"{t}.tif") for t in prow["tiles"].split(";") if t]
    b = geom.bounds
    arr, tr = merge(
        srcs,
        bounds=(b[0] - 0.01, b[1] - 0.01, b[2] + 0.01, b[3] + 0.01),
        nodata=np.nan,
        dtype="float32",
    )
    for s in srcs:
        s.close()
    z = arr[0].astype(float)
    inside = ~geometry_mask([geom.__geo_interface__], out_shape=z.shape, transform=tr)
    z = np.where(inside & (z > 0), z, np.nan)
    dy = abs(tr.e) * np.pi / 180 * R_EARTH
    dx = abs(tr.a) * np.pi / 180 * R_EARTH * np.cos(np.radians(0.5 * (b[1] + b[3])))
    filled, recv, order = priority_flood(z, dx, dy)
    area = accumulate(order, recv, dx * dy)
    p = mean_at(str(er.CHELSA), b, 65535.0, 1e-3)
    pet = mean_at(f"zip://{er.ARIDITY}!{er.ARIDITY_ET0}", b, 65535.0, 1e-3)
    runoff = max(budyko(p, pet), 0.1 * p, 0.01)  # 생성기의 바닥값과 같음
    q = area * runoff
    f = filled.ravel()
    c = np.arange(z.size)
    r = np.where(recv >= 0, recv, c)
    nx = z.shape[1]
    step = np.hypot((c % nx - r % nx) * dx, (c // nx - r // nx) * dy)
    keep = np.isfinite(f) & (area >= A_MIN_M2)
    if keep.sum() < 100:
        return None
    root = int(np.nanargmax(np.where(np.isfinite(f), area, np.nan)))
    dis = []
    for th in THETAS:
        chi = chi_of(order, recv, q, step, keep, root, th)
        m = np.isfinite(chi)
        dis.append(disorder(f[m], chi[m]))
    chi = chi_of(order, recv, q, step, keep, root, THETA_USED)
    m = np.isfinite(chi)
    if m.sum() < 100:
        return None
    ks = float(np.polyfit(chi[m], f[m], 1)[0])
    return {
        "id": prow["OBSID1"],
        "region": prow["REGION_INT"],
        "area_km2": float(np.isfinite(f).sum() * dx * dy / 1e6),
        "n_river_cells": int(m.sum()),
        "precip_m_per_yr": p,
        "runoff_m_per_yr": float(runoff),
        "e_mm_per_yr": float(prow["EBE_mm_per_kyr"]) / 1000.0,
        "e_err": float(prow["EBE_ERR"]) / 1000.0,
        "theta": float(THETAS[int(np.argmin(dis))]),
        "disorder": [round(v, 4) for v in dis],
        "k_s": ks,
    }


def main() -> None:
    g, _ = er._octopus_frame(print)
    by_id = {str(r["OBSID1"]): r for _, r in g.iterrows()}
    rows = []
    with er.PILOT_BASINS.open(encoding="utf-8") as fh:
        for prow in csv.DictReader(fh):
            poly = by_id.get(prow["OBSID1"])
            if poly is None:
                continue
            row = basin(prow, poly.geometry if poly.geometry.is_valid else poly.geometry.buffer(0))
            if row:
                rows.append(row)
                print(
                    f"[강 맞춤] {row['id']} {row['region']}: θ {row['theta']:.3f}, k_s {row['k_s']:.0f}, 깎임 {row['e_mm_per_yr']:.3f} mm/yr, 유출 {row['runoff_m_per_yr']:.2f} m/yr"
                )
    th = np.array([r["theta"] for r in rows])
    d = np.array([r["disorder"] for r in rows])
    rel = d / d.min(axis=1, keepdims=True)
    rng = np.random.default_rng(0)
    boot = [
        THETAS[int(np.argmin(np.median(rel[rng.integers(0, len(rows), len(rows))], axis=0)))]
        for _ in range(2000)
    ]
    e = np.array([r["e_mm_per_yr"] for r in rows])
    ks = np.array([r["k_s"] for r in rows])
    ok = (e > 0) & (ks > 0)
    a, b = np.polyfit(np.log(e[ok]), np.log(ks[ok]), 1)
    res = np.log(ks[ok]) - (a * np.log(e[ok]) + b)
    r2 = 1 - res.var() / np.log(ks[ok]).var()
    lin = np.log(ks[ok] / e[ok])
    out = {
        "n_basins": len(rows),
        "theta_median": float(np.median(th)),
        "theta_iqr": [float(v) for v in np.percentile(th, [25, 75])],
        "theta_joint": float(THETAS[int(np.argmin(np.median(rel, axis=0)))]),
        "theta_joint_90": [float(v) for v in np.percentile(boot, [5, 95])],
        "ks_at_1mm": float(np.exp(b)),
        "ks_exponent": float(a),
        "ks_r2": float(r2),
        "ks_log_sd": float(res.std()),
        "ks_at_1mm_linear": float(np.exp(np.median(lin))),
        "basins": rows,
    }
    print(json.dumps({k: v for k, v in out.items() if k != "basins"}, ensure_ascii=False, indent=1))
    if len(sys.argv) > 1:
        Path(sys.argv[1]).write_text(
            json.dumps(out, ensure_ascii=False, indent=1) + "\n", encoding="utf-8"
        )


if __name__ == "__main__":
    main()
