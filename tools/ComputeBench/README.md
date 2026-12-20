# tools/ComputeBench — CPU · SIMD · GPU 커널 벤치마크

> 지형 생성기의 격자 단위 수치 연산을 단일 스레드 CPU, SIMD 벡터화, 멀티코어 병렬 + SIMD, 그리고 `ILGPU` 가속기(GPU)에서 동일하게 실행해 소요 시간을 비교하는 독립 실험 도구입니다. 메모리 할당·해제와 호스트↔디바이스 복사 시간까지 포함해 실제 이득이 있는지 사전 검증할 때 사용하며, 기본 솔루션(`Gaia.slnx`)과 Godot 프로젝트는 `ILGPU`에 의존하지 않습니다.

This optional development tool compares the same finite, non-negative element-wise field transform on scalar CPU, SIMD CPU, CPU parallel + SIMD, and a detected ILGPU accelerator. GPU measurements include buffer allocation/disposal, host-to-device copies, synchronization, and device-to-host copy. Accelerator creation and JIT compilation are reported separately as startup cost.

`lab` 프로필 크기(6,291,456칸) 기준 실행 예시:

```bash
dotnet run --project tools/ComputeBench/ComputeBench.csproj -c Release -- --size 6291456 --repeats 7
```

- 사용 가능한 GPU 가속기나 드라이버가 없는 환경에서도 CPU(스칼라·SIMD·병렬) 측정은 정상 완료되며, 리포트에 CPU 폴백 여부가 기록됩니다.
- GPU 실행 결과는 스칼라 기준 출력과 수치 일치 여부를 검증한 뒤에만 보고됩니다. 데이터 전송 비용까지 포함한 벤치마크에서 명확한 성능 이점이 확인된 커널만 본 생성기 도입을 검토합니다.
