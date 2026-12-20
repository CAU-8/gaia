# configs/learned — 데이터 기반 보정 설정 (계획)

생성기의 핵심 침식·사면 매개변수(하천 오목도 $\theta$, 기준 강 가파름 $k_s$, 암석별 임계 경사 $S_{\text{crit}}$)는 현재 문헌 기본값과 초기 수동 보정값(`configs/planets/earth.toml`)을 사용합니다. 실제 지구 지형·침식률 데이터(Copernicus GLO-90, RiverATLAS, OCTOPUS)로부터 이 매개변수들을 역산해 맞추면, 코드 수정 없이 이 폴더에 보정 설정 파일을 저장해 덮어쓰도록 설계되어 있습니다(설계도 6장). 현재 역산 학습 스크립트는 아직 구현되지 않았습니다.

- 보정 파일은 행성 설정과 같은 파일명(예: `configs/learned/earth.toml`)과 동일한 키(`landscape.theta`, `landscape.k_ref`, `landscape.s_crit_default` 등)로 작성하며, `Config.LoadConfig`가 자동으로 읽어 기본값을 덮어씁니다.
- OCTOPUS 데이터를 사용해 도출한 계수 파일에는 코드 라이선스(MIT)와 구분되도록 파일 상단에 `# 라이선스: CC BY-NC-SA 4.0, OCTOPUS 유래` 고지를 명시합니다.
- 각 파일 상단 주석에는 생성에 사용한 분석 스크립트, 입력 데이터 버전, Git 커밋 해시를 함께 기록합니다.
