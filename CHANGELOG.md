# Changelog

## 0.3.2 — 2026-11-27

- Public portable packages no longer include internal development handoffs.
- Build output is cleaned before packaging.
- Version metadata updated across GUI, MCP, manifests, tests and documentation.
- Added Windows GitHub Actions build and protocol/MCP smoke tests.

## 0.3.1 — 2026-11-27

- LQR displacement now uses signed `∫v_ms dt`, not clipped `x_pos_mm` differences.
- Short tests use absolute displacement ≤2 cm.
- Long tests use integrated displacement rate ≤0.5 cm/min.
- T33 learning window and converged steady window are scored separately.
- Validation: `t32_p2` HEALTHY, `t32_p2c` DEGRADED, `t32_long` FAIL.

## 0.3.0 — 2026-11-27

- Initial public release.
- UDP frame compatibility for 152 / 155 / 157 bytes.
- LQR state, `x_pos_mm` and adaptive `trim_int` support.
- Explainable health scores, trend prediction and current-viewport PNG export.
- Local read-only MCP service.
