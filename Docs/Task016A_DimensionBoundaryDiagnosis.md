# Task 016-A — 발판 경계 차원 전환 롤백 진단

Runtime 수정 없이 저장된 `Prototype_DimensionTransition` 씬에서 물리 접촉을 관측했다. **롤백은 3D→2D에서 재현했으며, 보고된 2D→3D 롤백은 이번 재현 조건에서는 확인되지 않았다.** 확인한 3D→2D 실패를 미재현인 2D→3D 현상의 원인으로 단정하지 않는다.

1. **재현 성공 여부**

   A/B에서 원본 B, B/C에서 원본 C를 선택한 3D→2D 요청은 물리 적용 후 롤백했다. 실제 E키, InputReader, 자동 FixedUpdate와 기본 PhysicsScene에서도 같은 결과를 확인했다. A와 B 중앙 및 아래 표의 2D→3D 요청은 성공했다.

2. **발생 위치와 조건**

   저장된 원본 BoxCollider의 실제 bounds는 다음과 같다. 발판 사이에는 Z 방향으로 1m의 겹침이 있다. 경계 검증 지점은 겹침의 중간인 Z=-1.5, Z=1.5 부근이며, 원본 발판의 끝부분도 추가 검사했다.

   | 발판 | 원본 깊이 X | Z 범위 | 상단 Y |
   | --- | ---: | --- | ---: |
   | A | -5 | -5 ~ -1 | 0 |
   | B | 5 | -2 ~ 2 | 0 |
   | C | -10 | 1 ~ 5 | 0 |

   | 위치 및 요청 시 원본 | 2D→3D | 3D→2D |
   | --- | --- | --- |
   | A 중앙 Z=-3 | 성공 | 성공 |
   | B 중앙 Z=0 | 성공 | 성공 |
   | A/B, A 선택 | 정지, 계속 이동, 반대 입력 모두 성공 | 같은 3조건 모두 성공 |
   | A/B, B 선택 | 같은 3조건 모두 성공 | 같은 3조건 모두 적용 후 롤백 |
   | B/C, B 선택 | 같은 3조건 모두 성공 | 같은 3조건 모두 성공 |
   | B/C, C 선택 | 같은 3조건 모두 성공 | 같은 3조건 모두 적용 후 롤백 |

   선택 상태는 해당 발판 중앙에서 실제로 걸어 접근해서 만들었다. contacts나 선택 이력에 값을 주입하지 않았다. 이동 요청 직전 Vz는 약 ±5.88이며, 반대 입력은 이동 중 요청 시점부터 입력을 반전했다. 관성 때문에 즉시 속도 방향이 바뀌지는 않는다.

   추가 2D→3D 검사에서 A 끝 안쪽 Z≈-1.26에는 이미 B, B 시작 안쪽 Z≈-1.74에는 이미 A가 선택되었다. B 끝 안쪽 Z≈1.74에는 C, C 시작 안쪽 Z≈1.26에는 B가 선택되었다. 이 결과를 강제로 바꾸지 않고 실제 선택된 원본으로 전환했고 4건 모두 성공했다.

3. **요청부터 롤백까지의 상태 변화**

   정지한 A/B 원본 B 사례의 실제 로그이다. 요청 ID=2, Z=-1.494251, Y=1, 속도=(0,0,0)이다.

   | 물리 단계 | Rigidbody X | 논리 차원 | 상태 | 접지 및 선택 | 완료 검증 |
   | --- | ---: | --- | --- | --- | --- |
   | 646, 요청 수락 | 5 | 3D | Transitioning | B, 13/13 | 아직 물리 적용 전 |
   | 647, 물리 적용 직후 | 0 | 3D | Transitioning | 관측 초기화로 새 접촉 대기 | NotGrounded |
   | 647, 실제 시뮬레이션 후 | 0 | 3D | Transitioning | A, 13/13, A와 B 접촉 | SupportChanged |
   | 648~654, 후속 시뮬레이션 후 | 0 | 3D | Transitioning | A 유지, 정상 접지 | SupportChanged |
   | 655, 8번째 검증 실패 및 복원 | 5 | 3D | Ready | 새 원본 접촉 대기 후 B 접지 | ExecutionFailed 확정 |

   물리 표현과 위치가 잠시 목표 모드로 바뀐다. `CurrentDimension`은 성공 확정 전까지 3D를 유지한다. 따라서 이 로그에서 논리 차원이 2D로 커밋되었다가 되돌아간 것은 아니다. B/C 원본 C 사례는 X=-10→0→-10이고 동일한 실패 흐름이다. 취소 요청이나 Cancelled 결과는 발생하지 않았다.

4. **실제 실패한 처리 단계**

   `DimensionPhysicsTransition.ValidateCompletion()`의 선택 지지면 동일성 검사에서 실패했다. 새 접촉이 없는 첫 적용 직후에는 NotGrounded가 관측되지만, 첫 실제 시뮬레이션 후부터는 접지된 상태에서 SupportChanged이다. `contactWaitSteps=8`의 대기 후 `Fail("Target physics/contact validation: SupportChanged")`가 실행되고, 세션이 `ExecutionFailed`로 중단하며 위치와 모드를 복원했다.

   이 실패는 요청 전 검증 거부와 다르다. 비교용 공중 요청은 `NotGrounded`로 즉시 거부되었고, 요청 ID 발급, 물리 적용, 롤백이 모두 없었다.

5. **SupportSurface 선택 결과**

   - A/B 정지 중간: 전환 전 원본 B, 전환 후 실제 접촉 A와 B, 두 후보 모두 13/13 및 DepthDistance=5. 선택기는 ID 순위에 따라 A를 선택했다.
   - B/C 정지 중간: 전환 전 원본 C, 전환 후 실제 접촉 B와 C, 두 후보 모두 13/13. DepthDistance는 B=5, C=10이므로 B를 선택했다.
   - 모드 변경의 `GroundDetector.ConfigureGeometry()`가 contacts와 `retainedSupportCollider`를 초기화한다. 최초 새 접촉 시 `retainedSupport=None`이므로 이전 발판의 15%포인트 유지 조건은 적용될 incumbent가 없다. 다음 단계부터는 새로 선택된 A 또는 B가 유지된다.
   - 선택기 자체는 기존 13개 샘플, 지지 비율, 깊이 거리, ID 순위 및 15%포인트 히스테리시스대로 동작했다.

6. **원본 깊이 및 목표 위치 검증 결과**

   A/B 정지 원본 B의 목표는 `(0, 1, -1.494251)`, B/C 정지 원본 C의 목표는 `(0, 1, 1.505706)`이었다. 원본 깊이는 각각 5와 -10으로 보존되었고, 원본 및 투영 Collider 매핑도 유지되었다. 초기 위치 계산과 정지 중 매 단계의 목표 지지 영역 재계산은 모두 `Failure=None`, 즉 성공이었다. 2D→3D에서는 선택한 원본의 X=-5, 5, -10으로 배치한 뒤 새 원본 접촉을 확인하고 성공했다.

   이동 롤백 사례는 **최초 SupportChanged 시점에는 지지 영역 검사도 성공**했지만, 대기하는 동안 잔존 속도로 계속 이동해 나중에 OutsideSupport가 추가 관측되었다. 예를 들어 A/B 원본 B의 계속 이동 사례는 첫 적용 후 Z≈-1.58에서 SupportChanged 및 geometry=None이었고, 단계 57의 Z≈-2.24부터 geometry=OutsideSupport였다. 이 후속 지지 영역 이탈을 최초 실패 원인으로 보고하지 않는다.

7. **실제 접촉 후보와 지지 판정 결과**

   정지 롤백 사례에서 원래 계획한 목표 투영 Collider도 유효한 접촉 후보에 남았다. 양쪽 접촉 normal=(0,1,0), separation=0, Y=1, Vy=0이며 `IsGrounded=true`였다. 따라서 원본 B와 C의 접촉 자체가 실패한 경우와 구분된다.

   실제 E키 자동 물리 사례에서도 A/B는 A=13/13, B=12/13으로 A 선택, B/C는 B가 선택되어 동일한 SupportChanged를 보였다. 두 사례 모두 원래 목표 Collider의 실제 상향 접촉이 있었다. 수동 물리 진단에서만 생긴 현상이 아니다.

   raw collision callback, GroundDetector 접촉 캐시, 유효 후보 및 최종 선택을 별도로 저장했다. callback 도착 중간을 완료된 후보 집합으로 취급하지 않고 시뮬레이션이 끝난 뒤 비교했다. 접촉 후보 갱신 지연으로 8단계를 소비한 증거는 없었다.

8. **중첩 충돌 예외 영향**

   경계 롤백의 초기 overlap pair, 소유 예외 및 전체 native IgnoreCollision 쌍은 모두 빈 목록이었다. 계획한 목표 지지 Collider의 IgnoreCollision도 false였다. 정상 지지 접촉을 중첩 예외가 제외해서 발생한 롤백이라는 증거는 없다.

   A 중앙은 씬에 배치된 `Overlap C - leave along Z then reapproach in 3D`와의 중첩 예외가 1개 있었지만 양방향 전환에 성공했다. 이 결과와 경계의 예외 0개 결과를 혼동하지 않았다.

9. **원인 분석 및 근거**

   확인한 원인은 **다중 지지 접촉에서 선택된 대표 지지면과, 전환 계획이 요구하는 목표 지지면을 동일한 것으로 가정한 완료 조건의 충돌**이다. 투영 모드에서 기존 규칙대로 새 대표 지지면을 선택하면 다른 발판이 이길 수 있다. 계획된 목표 발판은 정상 접촉 중인데도 완료 검증은 `ground.SupportSurface` 한 개의 Collider, SourceCollider, SourceIdentity와 Id를 계획과 비교해 실패한다.

   근거는 첫 완료 물리 단계에서 동시에 기록된 다음 값이다: 목표 지지 영역 성공, 계획 목표의 실제 상향 접촉, IsGrounded=true, 두 유효 후보, 다른 후보 선택, SupportChanged, 예외 쌍 없음. 원본 깊이 오류, 목표 위치 배치 실패, 갱신 지연이나 취소 콜백을 이 재현의 원인으로 볼 로그는 없다. Rigidbody 위치는 계획대로 적용되고 실패 시 원래 깊이로 복원되었다.

   다만 보고된 **2D→3D 롤백은 이번 조건에서 미재현**이다. 이 방향에서 별도 원인이 없다고 결론 내리지 않는다. 같은 증상이 남는다면 정확한 요청 전 위치, 선택 ID, 속도와 방향을 이번 trace와 비교해야 한다.

10. **권장 최소 수정 방법 — 이번 작업에서는 미적용**

    후속 작업에서 3D→2D 완료 조건의 동일성 대상을 대표 지지면 한 개에서 **계획된 목표 발판의 현재 유효 접촉**으로 분리하는 방법을 권장한다. GroundDetector가 이미 사용하는 법선, 속도, 접촉 거리, 갱신 유효성, geometry/mapping 및 IgnoreCollision 기준을 그대로 적용한 읽기 전용 조회가 필요하다. 계획된 원본 identity, Collider, Id와 깊이도 계속 검증해야 한다.

    대표 지지면이 다르다는 이유만으로 실패시키는 대신, 계획한 목표 Collider가 같은 접지 기준으로 실제 지지 후보인지 확인하는 범위의 수정이다. 목표 접촉 자체가 없거나 유효하지 않으면 기존 대기와 실패 및 롤백을 유지해야 한다. `IsGrounded`만 확인해 무조건 성공시키거나 SupportChanged 전체를 무시하는 수정은 적절하지 않다.

11. **기존 설계에 미치는 영향**

    제안은 향후 완료 계약을 분리하는 변경이다. GroundDetector의 접지 기준, 대표 SupportSurface 선택, 13개 샘플과 15%포인트 히스테리시스, 원본 깊이 정렬, 지형 Collider, 이동 및 점프 수치를 변경할 필요는 없다. 완료 후의 대표 SupportSurface는 기존 규칙의 결과인 A 또는 B일 수 있고, 다음 2D→3D 요청도 그때 선택된 발판을 사용한다. 이 후속 동작은 수정 검증에 포함해야 한다.

    이번에는 테스트와 이 보고서만 추가했다. 시작 시점 SHA-256과 비교한 기존 191개 파일(Scripts 70, Scenes 6, Tests 86, ProjectSettings 29)의 변경은 0개이다. 브랜치 `feature/dimension-controller`, HEAD `bd125294982b2036f47198e0087dfe34a2401530`을 유지했고 Git 브랜치 전환, 커밋, Push, 병합을 수행하지 않았다.

12. **신규 진단 테스트 결과**

    `DimensionBoundaryTransitionDiagnosticsTests`: **34/34 통과**. 중앙 및 양방향 경계 28개, 원본 끝부분 실제 선택 4개, 공중 거부 1개, E키 자동 물리 통합 1개이다. E키 통합은 두 경계에서 양방향을 각각 실행하므로 총 trace는 37개이다. 결과는 성공 28건, 적용 후 롤백 8건, 실행 전 거부 1건이다.

    이것은 현재 현상을 재현하고 구분하는 characterization 테스트이다. 통과는 Runtime 결함을 수정했다는 뜻이 아니다. 알려진 롤백 사례는 실제 적용, 계획 목표의 새 접촉, SupportChanged 실패 사유와 복원을 검증한다. 중앙 등 정상 사례의 성공 기대값은 유지했고, 기존 테스트의 기대값을 변경하지 않았다.

    실행 예시:

    ```text
    unity command test run --mode playmode --filter DimensionBoundaryTransitionDiagnosticsTests --async-tests true --caller plugin --skill unity-pipeline --project-path C:\mokapbar\Unity\DimensionTraveler_Remake --format json
    ```

    `beforeMotor`, `beforeExecutor`, `afterExecutor`, `afterPhysics`와 요청 및 종료 snapshot을 JSON에 저장한다. 자동 루프는 GroundDetector 이후, Motor 이전의 observer와 executor 이후 observer 및 완료된 물리 단계에서 관측한다. 상태, 요청 ID, native Rigidbody 위치와 선속도 및 각속도, 실제 접촉, 후보별 샘플, 선택 이력, 계획 원본과 깊이, 목표 위치 및 지지 영역, 중첩 및 native 예외 목록, 검증 결과와 실패 사유를 포함한다. 테스트 reflection은 private 관측값 읽기에만 사용한다.

13. **기존 603개 회귀 테스트 결과와 증거 파일**

    전체 EditMode 및 PlayMode: **637/637 통과**, 실패, skip 및 inconclusive 0개, 소요 56.66초. Task 016의 기존 결과 목록과 `fullName`을 대조해 **기존 603/603 유지**, 누락 0개, 신규 34/34를 확인했다. 전체 실행 ID는 `49013a7a240b4b7ba7cb6adc023357a5`이다.

    - 테스트: [DimensionBoundaryTransitionDiagnosticsTests.cs](../Assets/_DimensionTraveler/Tests/PlayMode/DimensionBoundaryTransitionDiagnosticsTests.cs)
    - 전체 결과: [FullResults.json](../Logs/Task016A/FullResults.json)
    - 기존 테스트 이름별 대조: [RegressionComparison.json](../Logs/Task016A/RegressionComparison.json)
    - 파일 무변경 검증: [UnchangedFilesAudit.json](../Logs/Task016A/UnchangedFilesAudit.json)
    - 조건별 요약: [CaseSummary.json](../Logs/Task016A/CaseSummary.json)
    - A/B 정지 롤백: [3D-2D_AB_B_Stopped.json](../Logs/Task016A/Traces/3D-2D_AB_B_Stopped.json)
    - B/C 정지 롤백: [3D-2D_BC_C_Stopped.json](../Logs/Task016A/Traces/3D-2D_BC_C_Stopped.json)
    - 실제 E키 재현: [A/B](../Logs/Task016A/Traces/3D-2D_AB_B_Stopped_RealE.json), [B/C](../Logs/Task016A/Traces/3D-2D_BC_C_Stopped_RealE.json)
    - 정상 거부 비교: [Airborne](../Logs/Task016A/Traces/2D-3D_Center_A_Stopped_Airborne.json)

    Logs 폴더는 Git 제외 대상이므로 trace와 실행 결과는 로컬 증거 파일이다. 보고서와 신규 테스트는 저장소에서 검토할 수 있다.
