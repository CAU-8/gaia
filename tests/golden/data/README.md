# tests/golden/data — 단위 대조용 골든 데이터

이 폴더는 생성기를 초기 Python 버전에서 C#으로 이식할 때 C# 구현이 Python 원본과 비트 단위까지 동일한 출력을 내는지 검증하기 위해 저장해 둔 기준 데이터(골든 파일)입니다. 저장소 용량 규칙(파일당 1 MB 이하, [docs/conventions.md](../../../docs/conventions.md) 8절)에 맞춰 소형 테스트 케이스만 이곳에 커밋되어 있으며, Python 생성기가 삭제된 현재는 C# 리팩터링 시 수치 회귀를 막는 고정 기준선 역할을 합니다.

- **데이터 구조:** `<모듈>/<케이스명>.npz`(입력 배열 `in.<이름>`, 기대 출력 배열 `out.<이름>`)와 비배열 메타데이터를 담은 동명의 `.json` 파일 쌍으로 구성됩니다. 생성 당시 환경 정보는 `manifest.json`에 기록되어 있습니다.
- **플랫폼 특성:** 삼각함수·지수함수 등 초월 함수를 거치는 부동소수점 값은 생성 환경인 **macOS ARM64**의 수학 라이브러리(`libm`) 결과를 기준으로 삼습니다.
- **예외적으로 갱신 가능한 3가지 케이스:**
  1. **설정 파싱 케이스 (`core/config`의 `load_earth_*`, `overrides`):** `configs/planets/earth.toml`이나 프로필 TOML에 새 키를 추가하거나 기본값을 바꾼 경우 `uv run python tests/golden/refresh_config.py`를 실행해 갱신합니다. (주석만 수정한 경우에는 파싱 결과가 같으므로 갱신할 필요가 없습니다. 또한 골든 파일의 `digest`는 전체 설정의 `Config.HashOf` 값이며, 실행 매니페스트의 `config_digest`는 스레드 수를 제외하고 해싱한 `Config.Digest` 값입니다.)
  2. **발산 경계 거리 보간 예외 (`planet/transfer_*`):** 골든 파일 생성 이후 대륙 열곡 침강 계산을 정확히 하기 위해 발산 경계 양쪽에 부호 있는 거리를 부여해 보간하도록 개선했습니다([docs/pipeline.md](../../../docs/pipeline.md) 4.1절). 따라서 `PlanetMaterialsTests.TransferMaterialsMatchesPython`은 `dist_divergent_m` 필드에 한해 경계 인접 칸이 기존 값 이하인지만 확인하고, 새 거리 계산의 정확성은 `RiftDistanceTests`에서 별도로 검증합니다.
  3. **필드 메타데이터 표 (`core/fields/fields_table.json`):** `ConfigTests.FieldsTable`이 이 파일의 필드 정의(이름, 그룹, 단위, 자료형, 설명)와 `check_error` 문구를 `src/Gaia/Core/Fields.cs`의 `Fields.All`과 한 줄씩 대조합니다. 필드를 추가하거나 설명을 다듬을 때는 `Fields.cs`, `src/gaia_studio/fields.py`, 그리고 이 JSON 파일을 같은 커밋에서 함께 수정합니다.

## 골든 데이터 탐색 순서와 건너뜀 규칙

- `tests/Gaia.Tests/Golden.cs`의 `Golden.Load`는 ① `GAIA_GOLDEN` 환경 변수 경로 → ② `out/golden/` → ③ 이 폴더(`tests/golden/data/`) 순서로 케이스 파일을 찾습니다.
- 파일이 없을 때 `Golden.LargeCases` 목록에 등록된 대용량 케이스(현재 **27개 테스트**)만 정상적으로 건너뜁니다(`Skip`). 목록에 없는 케이스나 커밋되어 있어야 할 소형 파일이 누락된 경우에는 오타로 인해 테스트가 조용히 무시되지 않도록 즉시 실패 처리합니다.
