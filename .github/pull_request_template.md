## 무엇을 바꿨나

<!-- 한두 문장으로 핵심 변경 내용을 요약합니다. 관련 이슈가 있으면 #번호를 함께 적습니다. -->

## 왜 바꿨나

<!-- 이 변경이 해결하는 문제나 목적, 관련 설계도 장·인과 사슬·스케일(L0/L2/L3)을 적습니다. -->

## 어떻게 확인했나

<!-- 실행한 빌드·테스트 명령과 통과 결과, 측정 수치(화면 변경 시 전후 스크린샷)를 적습니다. -->

## 점검 목록

- [ ] `dotnet build Gaia.slnx && dotnet test --solution Gaia.slnx` 통과
- [ ] `dotnet format Gaia.slnx --verify-no-changes` 통과
- [ ] `uv run pytest -m "not slow"` 통과
- [ ] `uv run ruff format . && uv run ruff check .` 통과
- [ ] 공개 함수·메서드 문서 주석에 물리 단위와 배열 형상을 명시함
- [ ] 하드코딩된 절대 경로, `System.Random` 등 비결정론적 난수, `analysis/` 밖의 GPL import 없음
- [ ] 1 MB를 초과하는 바이너리 파일을 커밋하지 않음
- [ ] 외부 오픈소스 코드나 데이터를 추가했다면 `THIRD_PARTY_NOTICES.md`에 반영함
- [ ] 문서와 화면 문구가 `CLAUDE.md` 및 `Humanize.md` 기준을 따르며, 새 프로젝트 용어는 `docs/glossary.md`에 등록함
