# 함께 일하는 방법 (Contributing)

> 여러 팀원이 같은 저장소를 수정할 때 작업이 충돌하거나 깨진 코드가 `main` 브랜치에 들어가는 일을 막기 위한 협업 절차입니다. 모든 작업은 기능 브랜치에서 진행하고, 자동 테스트와 코드 리뷰 1명 승인을 거친 뒤 `main`에 병합합니다. 세부 코딩·설계 규칙은 [docs/conventions.md](docs/conventions.md)를 참고하세요.

## 처음 한 번: 개발 환경 구성

```bash
git clone https://github.com/CAU-8/gaia.git
cd gaia
./scripts/setup.sh            # macOS · Linux (엔진 작업 시 ./scripts/setup.sh --godot)
```

Windows에서는 PowerShell에서 실행합니다.

```powershell
powershell -ExecutionPolicy Bypass -File scripts\setup.ps1
```

- 생성기와 Godot 뷰어는 C#으로 작성되어 있으므로 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)가 먼저 설치되어 있어야 합니다(macOS: `brew install --cask dotnet-sdk`).
- 설치 스크립트가 패키지 관리 도구인 `uv`와 Python 3.13, 기본 의존성을 설치한 뒤 `tools/doctor.py`로 환경을 점검합니다. 마지막 줄에 `필수 실패 0개`가 나오면 준비가 끝난 상태입니다.
- 실제 지구 원자료(약 4.5 GB)까지 내려받으려면 `--data`(Windows는 `-Data`) 옵션을 추가합니다.

---

## 일상 작업 순서

### 1. 최신 `main`에서 작업 브랜치 만들기

```bash
git switch main && git pull
git switch -c feat/priority-flood
```

- 다른 팀원이 병합한 최신 코드를 먼저 받아야 나중에 충돌이 줄어듭니다.
- 브랜치 이름은 `종류/짧은-영어-설명` 형식을 씁니다(종류는 아래 '커밋 종류' 표 참고).

### 2. 수정 후 로컬 검증 실행하기

```bash
dotnet build Gaia.slnx && dotnet test --solution Gaia.slnx
dotnet format Gaia.slnx --verify-no-changes
uv run pytest -m "not slow"
uv run ruff format . && uv run ruff check .
```

| 실행 명령 | 검증 내용 | 소요 시간 (MacBook Air M3) |
|---|---|---|
| `dotnet build` + `dotnet test` | C# 경고 없는 컴파일, 단위·골든 대조·출력 해시 테스트 통과 여부 | 빌드 완료 기준 약 7~30초 |
| `dotnet format … --verify-no-changes` | C# 코드 포맷(`.editorconfig` 규칙) 준수 여부 | 약 12초 |
| `uv run pytest -m "not slow"` | CLI 산출물 무결성 및 웹 스튜디오·지구 비교 기능 테스트 | 약 30~40초 |
| `uv run ruff format . && uv run ruff check .` | Python 코드 포맷, import 규칙, 라이선스 격리 검사 | 수 초 이내 |

`engine/` 코드를 수정했다면 Godot 4.7.2 .NET 버전을 설치한 상태에서 엔진 스모크 테스트도 함께 실행합니다.

```bash
uv run pytest -m godot tests/test_engine.py
```

### 3. 커밋하기

```bash
git commit -m "feat(hydro): Priority-Flood 웅덩이 메우기 구현"
```

커밋 메시지는 `종류(범위): 한국어 요약` 형식으로 작성합니다. 범위에는 수정한 모듈 이름을 적습니다(`core`, `planet`, `hydro`, `landscape`, `subsurface`, `bake`, `noise`, `cli`, `engine`, `studio`, `compare`, `docs` 등).

### 4. 푸시하고 Pull Request 열기

```bash
git push -u origin feat/priority-flood
gh pr create
```

PR 템플릿(`.github/pull_request_template.md`)의 체크리스트를 채우고, 리뷰어가 무엇을 왜 바꿨는지 1분 안에 파악할 수 있도록 핵심을 적습니다.

### 5. 리뷰 후 병합하기

- 팀원 1명 이상의 승인과 GitHub Actions CI 통과를 확인한 뒤 **Squash Merge**로 병합합니다. 기능 하나가 `main` 히스토리에 커밋 한 줄로 깔끔하게 남도록 하기 위해서입니다.
- 병합이 끝난 작업 브랜치는 삭제합니다.

---

## 막혔을 때

| 증상·오류 메시지 | 원인 | 해결 방법 |
|---|---|---|
| `dotnet format … --verify-no-changes` 실패 | C# 코드 들여쓰기·스타일이 `.editorconfig`와 다름 | `dotnet format Gaia.slnx`를 실행해 자동 정렬합니다 |
| `ruff format --check` 또는 `ruff check` 실패 | Python 포맷 또는 import 정렬·린트 규칙 위반 | `uv run ruff format .` 및 `uv run ruff check --fix .`를 실행합니다 |
| 빌드 시 `CS…` 경고가 오류로 처리되어 중단됨 | 이 저장소는 코드 품질 유지를 위해 경고를 오류(`TreatWarningsAsErrors`)로 취급함 | 경고를 끄지 말고 해당 코드를 수정합니다 |
| C# 테스트에서 `큰 golden 사례 … 가 없어 건너뜁니다` 출력 | 대용량 골든 파일(27건)은 저장소 용량 규칙상 커밋하지 않음 | 정상 동작입니다. 커밋된 소형 골든 테스트와 출력 해시 테스트로 검증됩니다 |
| `pytest`에서 `Godot 4.7.2 .NET … 없습니다`로 건너뜀 | 로컬에 Godot .NET 버전이 설치되지 않음 | 엔진 수정 작업이 아니라면 정상이며, 필요 시 `./scripts/setup.sh --godot`으로 설치합니다 |

---

## 커밋 종류

| 종류 | 사용 시점 |
|---|---|
| `feat` | 새로운 기능 추가 |
| `fix` | 버그 수정 |
| `docs` | 문서 수정 |
| `test` | 테스트 추가·보완 |
| `refactor` | 외부 동작 변경 없는 코드 구조 개선 |
| `perf` | 실행 속도·메모리 사용량 최적화 |
| `chore` | 빌드 설정, 패키지 의존성, 스크립트 정비 |
| `data` | 데이터 매니페스트, 다운로드 도구, 테스트 픽스처 갱신 |
| `exp` | `analysis/` 내 일회성 분석·실험 스크립트 |

---

## 코드 리뷰 확인 항목

- 변경한 로직을 검증하는 테스트가 포함되어 있으며, 수치 허용 오차(tolerance)에 근거 주석이 있는가?
- 공개 함수·메서드의 문서 주석(C# `///`, Python docstring)에 물리 단위(`m`, `yr`, `m/yr` 등)와 배열 형상이 명시되어 있는가?
- 하드코딩된 절대 경로, `System.Random` 등 비결정론적 난수, `analysis/` 외부의 GPL 패키지 import가 없는가?
- 외부 오픈소스 코드나 실제 지구 데이터를 추가했다면 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)에 출처와 라이선스를 기록했는가? ([docs/conventions.md](docs/conventions.md) 9절)
- 문서와 화면 문구가 [CLAUDE.md](CLAUDE.md) 및 [Humanize.md](Humanize.md) 기준에 맞게 자연스럽고 명확한가?
- [설계도](docs/design/blueprint.md)와 어긋나는 변경이라면 설계도 개정을 먼저 논의했는가?

---

## 패키지 추가 규칙

```bash
uv add <패키지> --group <dev|data|analysis|gpl|notebook>   # Python 의존성 추가
dotnet add <프로젝트> package <패키지>                      # C# NuGet 패키지 추가
```

- Python은 `pyproject.toml`과 `uv.lock`, C#은 해당 프로젝트의 `packages.lock.json`을 반드시 함께 커밋합니다.
- PR 본문에 패키지 도입 이유와 라이선스(MIT 호환 여부)를 명시합니다.
- `pip install`은 팀원 간 패키지 버전 불일치를 일으키므로 사용하지 않습니다.

---

## 금요일 통합 점검과 GitHub 브랜치 보호 설정

매주 금요일에는 주간 PR을 병합한 뒤 데모 빌드가 처음부터 끝까지 정상 동작하는지 확인합니다. 과학 계산 모듈은 데모 빌드에 연결되어 작동해야 완료된 것으로 인정합니다.

**저장소 관리자 초기 설정 ([CAU-8/gaia](https://github.com/CAU-8/gaia)):**
- `Settings → Branches → main` 보호 규칙:
  - Pull Request 필수 및 리뷰 승인 1명 이상 필수
  - 필수 상태 검사(Status checks): `.github/workflows/ci.yml`에 정의된 작업 표시 이름인 `린트 (ruff)`, `C# 빌드·대조 시험`, `테스트 (ubuntu-latest)`, `테스트 (windows-latest)`, `테스트 (macos-15)` (추가 커밋 푸시 시 기존 승인 무효화 활성화. Godot 스모크 테스트 작업인 `엔진 연기 시험 (Godot 4.7.2 .NET)`은 매 PR마다 실행되나 필수 차단 목록에서는 제외)
- `Settings → General → Pull Requests`: **Allow squash merging**만 활성화하고 **Automatically delete head branches**를 켭니다.
