# Dimension Controller — 차원 상태 및 전환 요청 관리

Task 014부터의 구현 기록이다. Task 014 단계에서 실행 성공은 **테스트 실행 주체의 완료 확인**이며, 뒤의 Task 015~017에서 실제 위치, 물리, 카메라를 연결했다. 현재 카메라 연결 환경의 요청 제한은 **Task 017-A**, 전체 구성과 최종 통합 검증은 **Task 018**, 깊이 이동 시 카메라 보정은 **Task 020**, 기본 3D 방향과 복귀 정책 및 최신 관련 검증은 문서 끝의 **Task 021**을 따른다. 과거의 고정 쿨다운, Blend 중 재전환 허용 및 성공 확정 때만 수행하던 Warp 설명은 해당 단계의 기록이다.

## 상태와 소유권

| 타입 | 값 | 의미 |
| --- | --- | --- |
| `DimensionMode` | `Dimension3D`, `Dimension2D` | Controller가 소유하는 현재 차원. Inspector 초기값은 3D |
| `DimensionTransitionState` | `Ready` | 새 요청의 실제 조건을 검사할 수 있음 |
| | `Transitioning` | 실행 결과 대기. 현재 차원 유지, 추가 요청 거부 |
| | `Cooldown` | 성공 완료 이후 재입력 제한. 입력을 저장하지 않음 |

```mermaid
stateDiagram-v2
    [*] --> Ready
    Ready --> Transitioning: 유효 요청 및 실행 주체 존재
    Transitioning --> Cooldown: 성공 통지 및 완료 조건 재검증
    Transitioning --> Ready: 실패 / 취소 / 조건 무효 / 실행 주체 중단
    Cooldown --> Ready: 카메라 Blend 종료 또는 독립 실행의 제한 시간 경과
```

카메라 Gate가 없는 독립 실행에서만 `CooldownSeconds` 타이머를 사용하며, 0이면 성공 직후 Ready로 복귀한다. 카메라가 연결되면 타이머를 대체해 실제 Blend 상태를 조회한다. 요청 거부는 차원과 실행 요청을 변경하거나 입력을 저장하지 않는다. 실행 주체 중단과 독립 실행의 타이머 만료는 `Update` 및 새 요청 직전에 처리한다.

## 클래스와 책임

Runtime 네임스페이스는 `DimensionTraveler.Dimension`, 어셈블리는 기존 `DimensionTraveler.Runtime`이다.

| 파일 | 책임 |
| --- | --- |
| [DimensionController.cs](../Assets/_DimensionTraveler/Scripts/Dimension/DimensionController.cs) | MonoBehaviour 진입점. 같은 객체의 GroundDetector 조회, 입력 구독, 게임 시간 및 수명 연결 |
| [DimensionTransitionSession.cs](../Assets/_DimensionTraveler/Scripts/Dimension/DimensionTransitionSession.cs) | Controller 전용 내부 상태 기계. 승인, 완료 재검증, 요청 ID, 취소, 쿨다운 관리 |
| [DimensionTransition.cs](../Assets/_DimensionTraveler/Scripts/Dimension/DimensionTransition.cs) | 차원/상태/결과 enum, 읽기 전용 요청 값, 최소 실행 인터페이스 |
| [InputReader.cs](../Assets/_DimensionTraveler/Scripts/Input/InputReader.cs) | 기존 이동/점프와 함께 차원 전환 누름 이벤트 전달 |
| [ManualDimensionTransitionExecutor.cs](../Assets/_DimensionTraveler/Tests/PlayMode/ManualDimensionTransitionExecutor.cs) | PlayMode 테스트 어셈블리 안의 수동 완료 주체. 실제 전환 동작 없음 |

Session은 외부 컴포넌트에 공개되지 않는다. EditMode에서는 기존 `InternalsVisibleTo`를 통해 실제 상태 기계를 직접 검증한다. 새로운 접지 인터페이스, 별도 지형 레지스트리, 비동기 작업 프레임워크나 이벤트 버스는 만들지 않았다.

## 요청과 읽기 전용 조회

- `RequestToggle()`은 현재 차원의 반대 차원으로 요청한다.
- `RequestTransition(DimensionMode target)`은 명시 목표로 요청한다.
- `CancelTransition()`은 현재 실행을 취소하고 원래 차원과 Ready를 유지한다.
- `CurrentDimension`, `TransitionState`, `ActiveTransition`은 외부 setter가 없다.
- `ActiveTransition`은 실행 중에만 값이 있는 nullable 읽기 전용 구조체다. `Id`, `From`, `Target`, 승인 당시 `Support`, 2D→3D의 `SourceDepth`를 제공한다.
- `LastTransitionId`는 가장 최근 승인 실행의 ID이며, 완료 후에도 남는다. ID는 Controller 수명 안에서 증가하고 재활성화 시 초기화하지 않는다.
- `LastRequestResult`는 마지막 요청/완료 처리 결과다. 중복 요청을 거부하면 그 거부 이유로 갱신되고, 진행 중 실행이 완료되면 완료 결과로 갱신된다.
- `LastTransitionResult`는 가장 최근 승인 실행의 상태/결과다. 추가 요청 거부로 덮어쓰지 않으므로 실행 결과를 별도로 확인할 수 있다.
- `CanToggle`과 `EvaluateTransition(target)`은 현재 조건을 조회하며 요청 제출, 결과 변경, 선택 이력 갱신이나 입력 재실행을 하지 않는다. 카메라 Gate 연결 시 `TransitionState`를 포함해 현재 Blend 제한을 즉시 반영하므로 다음 Update를 기다리지 않는다. 독립 실행의 타이머는 다음 Update 또는 실제 요청 전까지 Cooldown으로 조회될 수 있다.

요청은 승인 시 Accepted를 반환한다. 실행 주체가 `BeginTransition` 안에서 동기 완료하면 Succeeded 또는 해당 실패 결과를 즉시 반환한다. 비동기 완료의 최종 결과는 위 조회 속성으로 확인한다.

## 실제 접지와 지지 원본 조건

Controller는 활성 `GroundDetector.State`를 읽는다. `GroundDetector.IsGrounded`와 같은 실제 접지 판정이며 Motor의 코요테 기회나 점프 버퍼를 참조하지 않는다. Detector가 없거나 비활성이면 공중으로 취급한다. Probe, UI, 애니메이션, 이전 발판으로 접지를 대신하지 않는다.

승인 순서는 Controller 활성 → 진행 상태 → 목표 enum 및 동일 차원 → 실제 접지 → 지지 원본 → 필요한 깊이 → 실행 주체 가용성이다.

양방향 모두 현재 접촉 Collider와 원본 Collider가 존재하고 enabled/active이며 Trigger가 아니어야 한다. 원본에는 비어 있지 않은 `SurfaceId`와 해당 Collider의 소유 관계가 유효한 `SupportSurfaceIdentity`가 있어야 한다. Identity의 enabled만으로 물리 원본을 무효화하지 않는 기존 메타데이터 규약은 유지한다.

- 3D→2D: 위 유효 접지/원본 조건을 확인하되 원본 깊이 작성은 요구하지 않는다.
- 2D→3D: `SupportSurface.TryGetSourceDepth`로 명시 기준점의 유한한 월드 X를 읽어 요청에 보관한다. Collider bounds나 투영 평면 X=0으로 대체하지 않는다.
- 투영 접촉: 기존 `SupportSurface` → `ProjectionColliderLink` → 생성기의 현재 `ProjectionMapping` 조회를 사용한다. ID 중복, 해제된 매핑, 원본 제거/깊이 변경 등은 기존 매핑 유효성 검사에 반영된다.
- 일반 원본 접촉: 같은 GameObject의 Identity와 Collider를 사용한다. 전역 원본 목록을 새로 수집하지 않으므로 월드 전체 ID 유일성을 별도로 검사하지 않는다.

접지 자체는 Identity/깊이가 없어도 가능하다는 기존 규칙을 그대로 유지한다. 이 경우 Controller의 전환 요청만 거부한다. 투영 매핑 무효로 GroundDetector가 이미 접지를 해제한 경우에는 세부 원본 오류보다 NotGrounded가 먼저 반환된다.

## 결과 구분

| `DimensionRequestResult` | 의미 |
| --- | --- |
| `None` | 아직 요청 없음 |
| `Accepted` | 승인되어 실행 결과 대기 |
| `NotGrounded` | 실제 접지 없음 |
| `InvalidSupportSurface` | 현재 지지 Collider 또는 원본 Identity/Collider 무효 |
| `SourceDepthUnavailable` | 2D→3D의 명시 원본 깊이 조회 실패 |
| `AlreadyTransitioning` | 현재 실행 중 |
| `Cooldown` | 성공 후 재입력 제한 중 |
| `SameDimension` | 현재와 같은 목표 |
| `InvalidTarget` | 정의되지 않은 차원 enum |
| `ExecutorUnavailable` | 실행 주체 누락/비활성/파괴 또는 가용성 상실 |
| `ControllerDisabled` | Controller 비활성 또는 Awake 전 |
| `SupportChanged` | 완료 시 유효한 발판이 승인 당시 접촉/원본/ID/필요 깊이와 다름 |
| `ExecutionFailed` | 실행 주체 실패 결과 또는 BeginTransition 예외 |
| `Cancelled` | 실행 주체/호출자 취소 또는 Controller 비활성화 |
| `Succeeded` | 실행 주체 성공 통지 후 Controller의 조건 재검증 통과 |

효과음과 UI 피드백은 구현하지 않았다.

## 실행 인터페이스와 완료 처리

```csharp
public interface IDimensionTransitionExecutor
{
    bool IsAvailable { get; }
    void BeginTransition(DimensionTransition transition,
        Action<long, DimensionExecutionResult> complete);
    void CancelTransition(long transitionId);
}
```

Inspector의 `transitionExecutor`에는 이 인터페이스를 구현한 MonoBehaviour를 지정한다. 현재 Runtime에는 실제 구현체가 없으며, 참조가 없으면 ExecutorUnavailable로 거부한다. 자동 성공 대체는 없다. 테스트용 MonoBehaviour는 테스트 어셈블리에만 존재하고 기존 씬에는 추가하지 않았다.

실행 주체는 **Unity 메인 스레드에서** 전달받은 요청 ID와 Succeeded/Failed/Cancelled를 완료 콜백으로 돌려준다. 별도 스레드 디스패치, Coroutine 실행, 물리 변경을 Controller가 제공하지 않는다.

1. 승인 정보를 보관하고 Transitioning으로 변경한 후 BeginTransition을 호출한다. 승인만으로 CurrentDimension은 바뀌지 않는다.
2. 완료 ID가 현재 요청과 다르면 무시한다. 완료 후의 중복 통지는 차원이나 쿨다운을 바꾸지 않는다. 취소된 이전 요청의 늦은 통지도 새 요청에 영향을 주지 않는다.
3. 실패/취소는 현재 차원을 유지하고 Ready로 복귀한다. BeginTransition 예외도 ExecutionFailed로 같은 복구를 수행한다.
4. 성공 통지 시 실행 주체 가용성, 실제 접지, 현재 지지 원본과 필요 깊이를 다시 읽는다. 접촉 Collider, 원본 Collider/Identity, 원본 ID와 필요 깊이는 승인 당시 값과 같아야 한다. 무효/변경이면 성공을 확정하지 않고 해당 실패 이유로 복구한다.
5. 모든 조건을 통과한 경우에만 목표 차원으로 한 번 갱신하고 성공 시점부터 쿨다운을 시작한다.

실패/취소 시에는 활성 요청을 먼저 지운 뒤 실행 주체의 CancelTransition을 호출한다. 취소 처리 중 재진입한 완료도 무시한다. CancelTransition 예외가 상태 복구를 막지는 않는다. 실행 주체는 취소 시 자신이 시작한 작업을 정리해야 한다.

실행 주체가 비활성/파괴되면 다음 Update 또는 새 요청 직전 가용성 검사에서 실패로 복구한다. Controller 비활성화는 즉시 취소하고 입력 구독을 해제한다. 재활성화 시 현재 차원과 ID 이력을 보존한다.

현재 단계에서는 성공 완료 시점까지 동일 실제 접촉이 유지되어야 한다. 전환 중 접지 변화나 원본 제거는 완료 재검증에서 거부하며, 필요하면 호출자가 즉시 취소할 수 있다. 실행 주체가 활성 상태로 완료 통지를 영구 누락한 경우의 자동 타임아웃은 없다. 실행 주체가 완료/실패/취소를 반드시 통지하거나 호출자가 CancelTransition을 호출해야 한다.

## 쿨다운과 설정값

초기값은 **0.15초**다. Inspector와 공개 `CooldownSeconds` 설정으로 바꿀 수 있다. 음수는 0, NaN/Infinity는 0.15초로 정리한다. 잘못된 초기 차원 enum은 3D로 정리한다.

시간 축은 `Time.timeAsDouble`의 scaled gameplay time이다. 일시정지에서 시간이 멈추면 제한 시간도 멈춘다. 실행 중에 쿨다운을 소모하지 않는다. 완료 당시 설정으로 종료 시각을 확정하므로 진행 중인 쿨다운의 설정값을 나중에 바꿔도 해당 종료 시각은 변하지 않는다. 실패/취소에는 쿨다운이 없다.

차단된 입력을 저장/예약하지 않는다. 키 유지로 다음 전환을 실행하지 않으며 제한 종료 후 새 누름이 필요하다.

## InputReader 연결과 개발용 사용

기존 Player/Move, Player/Jump의 액션 복제, 활성화 및 입력 전달은 유지했다. 공유 `InputSystem_Actions.inputactions` 자산에는 변경이 없다.

Reader에 직렬화된 독립 Button 액션 `dimensionToggle`을 추가했다. 초기 키는 **E**이며 InputReader Inspector의 바인딩에서 변경할 수 있다. Awake에서 기존 방식대로 액션을 Clone하고 OnEnable/OnDisable/OnDestroy에서 활성화/정리한다.

performed의 누름 경계에서 `DimensionToggleRequested` 이벤트를 한 번 전달한다. canceled에서 누름 잠금을 해제하며 OnDisable에서 잠금도 초기화한다. Update에서 반복 요청하거나 쿨다운 입력을 버퍼링하지 않는다. Reader는 접지나 차원 상태를 검사하지 않는다.

Controller는 Inspector에서 지정한 Reader 또는 같은 GameObject의 Reader를 Awake에서 선택하고 OnEnable에서 이벤트를 구독한다. Reader 참조와 실행 주체 참조는 Awake 전 설정한다. 런타임 참조 교체 API는 이번 범위에 없다.

개발 테스트는 비활성 플레이어 객체에 초기 차원/Reader/실행 주체를 설정한 후 활성화하고 `RequestToggle` 또는 가상 키보드 누름으로 요청한다. 기존 저장 씬에는 Controller나 테스트 실행 주체를 자동으로 배치하지 않았다.

## 기존 문서 및 개발용 모드와의 관계

[PlayerMotor.md](PlayerMotor.md), [GroundDetector.md](GroundDetector.md), [WorldProjection.md](WorldProjection.md)와 실제 코드를 대조했다. 실제 접지와 코요테 자격 분리, 투영 원본 조회 및 현재 발판 선택 규약에서 새 불일치는 발견하지 않았다. 기존 문서의 "Dimension Controller 미구현" 설명과 테스트 개수는 해당 Task 시점의 기록이며 Task 014 상태/검증은 이 문서가 기준이다.

`PlayerMovementMode.TwoD/ThreeD`, `GroundGeometryMode`, `ProjectionPlayground`의 개발 설정은 DimensionMode와 별개다. Controller는 이 값을 자동 동기화하지 않는다. 테스트 완료 후 DimensionMode만 바뀌어도 기존 물리/이동 테스트 설정이 그대로인 것은 이번 단계의 명시적 범위다.

GroundDetector 기준, SupportSurface 선택, 이동/점프 수치, 원본/투영 Collider 필터, 카메라와 기존 씬은 변경하지 않았다. 원본 프로젝트는 사용하거나 수정하지 않았다.

## 현재 구현 범위와 Task 015~017 계획

현재 구현은 요청/결과/상태 및 입력 연결, 조건 재검증과 수명 관리까지다. 실제 플레이어 깊이 이동, 이동/물리 모드 전환, 카메라 전환, 충돌 예외, Physics Coordinator는 없다.

향후 실행 주체가 PlayerMotor, 플레이어 깊이 배치, World Projection의 물리 표현, GroundDetector 접촉 갱신과 카메라를 물리 경계에 맞춰 조율한다. 실행 실패 시 각 시스템의 롤백/정리 책임도 그 주체가 가져야 한다. 실제 물리 교체는 기존 접촉을 바꾸므로 현재의 "동일 접촉 유지" 완료 검증을 그대로 적용해서는 안 된다. 목표 위치 안전 검사, 전환 중 조건 검증과 물리 적용/복구 순서를 정한 후 성공 확정 계약을 확장해야 한다.

## 테스트 결과와 제약

검증 환경은 Unity 6000.7.0f1, 기존 Unity Test Framework와 Pipeline 1.1.0이다. 신규 테스트는 EditMode 33개와 PlayMode 10개, 총 43개다.

- EditMode: 초기값과 무변경 조회, 양방향 승인/깊이, 실제 접지와 코요테 구분, 원본 유효성, 동일/잘못된 목표, 실행 주체 누락, 중복 요청, 완료 시점 쿨다운, 실패/취소/예외 복구, 중복/오래된 완료, 완료 재검증, 설정값을 검증한다.
- PlayMode: 독립 3D PhysicsScene의 실제 착지/점프/코요테, 생성된 투영 발판의 원본 깊이, 프레임을 기다린 원본 파괴, 실행 중 접지/실행 주체 변경, 가상 키보드의 실제 InputReader 경로, 초기 비활성 및 키 변경과 구독 수명, 중복/쿨다운 입력 무시를 검증한다.
- 테스트 실행 주체는 완료 응답만 돌려준다. 실제 물리/카메라 전환 검증이나 사람의 하드웨어 조작 검증은 아니다.

개발 중 EditMode의 Collider 단독 제거 2건은 Identity의 RequireComponent 때문에 제거되지 않는 테스트 구성 오류였다. 원본 GameObject 제거로 수정했다. 최초 통합 실행의 입력 1건은 쿨다운 대기 동안 수동 PhysicsScene 접촉을 갱신하지 않아 실패했고, 실제 물리 단계를 다시 실행하도록 수정했다. 접지 기준이나 기존 기대값은 변경하지 않았다.

신규 관련 테스트 최종 실행은 **43/43 통과**, 실패/건너뜀/불확정 0개다. 실행 ID는 `b5a826cc48134d2986955c6aa06175b3`이며 [FocusedResults.json](../Logs/Task014/FocusedResults.json)에 기록했다. Logs는 Git 제외 로컬 증거 경로다.

최종 전체 실행은 **520/520 통과**, 실패/건너뜀/불확정 0개다. `test run --mode all --async-tests true`로 EditMode와 PlayMode를 함께 실행했다. 실행 ID는 `121bf832e87a45c2affad0741a66872e`, 소요 시간은 약 50.57초이며 [FullFinalResults.json](../Logs/Task014/FullFinalResults.json)에 모든 결과를 보존했다.

| 구분 | 기존 | 신규 | 최종 통과 |
| --- | ---: | ---: | ---: |
| 전체 | 477 | 43 | 520 |
| 신규 EditMode | — | 33 | 33 |
| 신규 PlayMode | — | 10 | 10 |

Task 013의 저장된 전체 결과와 테스트 이름을 대조해 기존 477개가 모두 그대로 통과했고 누락/회귀 실패는 0개였다. [RegressionComparison.json](../Logs/Task014/RegressionComparison.json)에 집계를 남겼다. 기존 테스트와 기대값은 변경하지 않았다.

최종 Unity Console은 **오류 0개, 경고 0개**, `compilationFailed=false`, 컴파일 진행 없음이다. Pipeline의 누적 기록 버퍼에는 개발 중 실패했던 테스트 실행의 오류 기록 2건이 남아 있으며 현재 Console 수와 다르다. Console을 수동으로 비우지 않았다. [ConsoleFinal.json](../Logs/Task014/ConsoleFinal.json)을 참고한다.

최종 Editor는 PlayMode 정지, sceneDirty=false, autoTick=false, runInBackground=false로 시작 상태를 복원했다. [EditorFinal.json](../Logs/Task014/EditorFinal.json)에 기록했다. 테스트가 만든 임시 InitTestScene은 실행 종료 후 남지 않았다. `git diff --check`를 통과했고, 기존 추적 파일 중 변경은 InputReader 한 파일이다. 상태 관리/테스트/문서는 새 파일로 추가했으며 브랜치 `feature/dimension-controller`와 HEAD `76b78c7817b4650ce604fe70a22e761ae0912dc0`를 유지했다.

## Task 015 — 차원별 위치 계산 및 Rigidbody 깊이 정렬

아래는 Task 015의 위치 처리 구현이다. 위 Task 014의 구현/테스트 이력을 보존한다. **위치 적용 성공은 전체 차원 전환 성공이 아니다.** 실제 충돌 표현 교체, 중첩 충돌 예외와 카메라 연결은 아직 구현하지 않았다.

### 책임과 파일

| 파일 | 책임 |
| --- | --- |
| [DimensionPositionPlan.cs](../Assets/_DimensionTraveler/Scripts/Dimension/DimensionPositionPlan.cs) | 계산 결과와 실패 사유, 위치 적용/복구 결과 |
| [DimensionPositionCalculator.cs](../Assets/_DimensionTraveler/Scripts/Dimension/DimensionPositionCalculator.cs) | 목표 깊이, 현재 매핑 및 생성 표현, 목표 발판의 상단 지지와 중첩 조회. 상태/위치 변경 없음 |
| [DimensionPositionPlacement.cs](../Assets/_DimensionTraveler/Scripts/Dimension/DimensionPositionPlacement.cs) | 활성 요청 확인, 적용 직전 재계산, 동일 Rigidbody의 위치 적용, 위치/속도 스냅샷과 롤백 |
| 기존 Controller 및 Session | 읽기 전용 `ValidateActiveTransition(id)` 추가. 기존 완료 재검증도 같은 검증 경로 사용 |
| [PositionOnlyDimensionExecutor.cs](../Assets/_DimensionTraveler/Tests/PlayMode/PositionOnlyDimensionExecutor.cs) | 격리된 테스트용 IDimensionTransitionExecutor. 위치만 적용하고 성공 완료를 통지하지 않음 |

별도 DimensionMode나 전환 상태 기계는 만들지 않았다. 위치 적용기는 Controller의 요청 ID에 묶인 단기 복구 스냅샷 하나와 이미 적용한 ID만 보관한다. ID 발급과 전환 상태 소유권은 기존 Controller에 있다.

### 위치 계산 규칙과 결과 데이터

계산 입력은 승인된 `DimensionTransition`, 같은 플레이어의 Rigidbody 및 명시적 WorldProjectionGenerator다. 현재 위치는 `Rigidbody.position`에서 읽는다. 순수 좌표 부분은 `TryCalculateTargetPosition(previous, target, sourceDepth, out position)`으로 분리했다.

| 방향 | 목표 X | Y/Z |
| --- | --- | --- |
| 2D→3D | 선택된 투영 접촉에 대응하는 원본의 명시 SourceDepth | 현재 Rigidbody 값 그대로 |
| 3D→2D | 기존 월드 투영 평면 X=0 | 현재 Rigidbody 값 그대로 |

투영 Collider X=0이나 원본 bounds 중심을 원본 깊이로 대체하지 않는다. 2D 요청에는 투영 SupportSurface, 3D 요청에는 일반 원본 SupportSurface를 요구한다. 코요테 기회를 접지로 대신하지 않는다.

`DimensionPositionPlan`은 readonly 값이다. 성공 여부/Failure, 요청과 From/Target/ID, PreviousPosition/TargetPosition, SourceId/SourceCollider/SourceDepth, 참조한 SupportSurface, TargetSupport, 읽기 전용 OverlappingColliders를 제공한다. 내부에는 같은 Rigidbody와 원본 ProjectionSourceData도 보관한다. 기본값은 성공 계획이 아니다. 계산은 Rigidbody나 차원 상태를 바꾸지 않으며 동일 입력에서 같은 목표를 반환한다.

실제 사용 경로는 `new DimensionPositionPlacement(controller, generator)` → `CalculateActive()` → `ApplyAtPhysicsStep(plan)`이다. CalculateActive는 활성 요청을 재검증하고, 적용 시에도 같은 요청이 현재 실행 중인지 먼저 확인한다. 오래된 계산을 영구 캐시하거나 적용 권한으로 취급하지 않는다.

### Task 014 조건 재사용

`DimensionController.ValidateActiveTransition(id)`는 기존 Session의 실제 GroundState, 원본 Identity/Collider/ID/필요 깊이, 실행 주체 가용성을 읽는다. 현재 요청이 없거나 ID가 다르면 새 결과 `StaleTransition`을 반환한다. 조회만으로 LastRequestResult, 차원 또는 진행 상태를 변경하지 않는다. 기존 성공 완료의 조건/복구 정책은 유지하면서 이 동일 검증을 재사용한다.

위치 계산기는 GroundDetector나 점프 자격을 다시 구현하지 않는다. 적용 직전 실제 접지가 달라졌거나 지지 원본이 무효라면 Controller 검증이 실패하고 위치를 쓰지 않는다. 정적 Calculate 호출 자체는 위치 계산 API이며, Controller 승인이나 차원 완료 API가 아니다.

### 원본 및 투영 표현 검증

기존 SupportSurfaceIdentity, ProjectionMapping, ProjectionColliderLink, BoxProjectionGeometry를 재사용한다.

1. 원본 Collider/Identity/명시 깊이를 확인한다. 원본은 활성, 비 Trigger, 정적이고 회전하지 않은 BoxCollider여야 한다. 기존 BoxProjectionGeometry의 양수 스케일 및 조상 회전 제한도 그대로 사용한다.
2. 전달받은 생성기는 활성이고 플레이어와 같은 PhysicsScene에 있어야 한다. 생성기의 현재 Mapping에서 선택한 **개별 원본 Collider**를 조회한다. 다른 Collider나 같은 ID의 임의 후보로 대체하지 않는다.
3. 해당 원본의 생성 표현과 Link가 존재하고 현재 매핑의 단일 원본/깊이가 일치해야 한다. 2D 접촉 표현은 이 생성기의 바로 그 표현이어야 한다.
4. 현재 원본 형상으로 계산한 예상 투영 Bounds와 실제 생성 표현의 Bounds를 대조한다. Refresh하지 않은 원본 형상 변경이나 생성기 정리는 거부한다.
5. 3D→2D의 목표 표현은 준비되어 있어야 하지만 **충돌이 활성화될 필요는 없다.** 기본 충돌 차단 상태의 생성 표현도 계산 가능하다. 계산기가 생성하거나 충돌 필터를 켜지는 않는다.

3D→2D도 준비된 투영 표현/매핑을 요구하므로 투영 생성에 필요한 명시 깊이가 없는 원본은 이 위치 단계에서 거부한다. 이는 Task 014의 일반 3D→2D 요청 승인 조건을 바꾼 것이 아니라 실제 목표 표현 준비 검증이다.

### 원본 상단 지지 영역과 플레이어 형상

목표 발판의 상단 지지 가능성을 검사하며 GroundDetector의 접지 판정이나 발판 선택 규칙을 바꾸지 않는다. 이는 배치 전 기하 검증이지 목표 위치에서 이미 실제 접지했다는 주장이 아니다.

현재 플레이어 형상 지원은 회전하지 않은 양수 스케일의 **Y 방향 CapsuleCollider, BoxCollider, SphereCollider와 이들로 구성한 복합 Collider**다. 실제 body에 붙은 활성 비 Trigger Collider를 읽으며 다른 Rigidbody에 속한 자식은 제외한다. 지원하지 않는 활성 형상을 조용히 생략하지 않고 UnsupportedPlayerShape로 거부한다.

- Collider center, 크기/반지름, 높이, 자식 오프셋과 실제 월드 스케일을 반영한다. Capsule의 반지름은 X/Z 스케일의 큰 값, 높이는 Y 스케일과 지름의 큰 값으로 계산한다.
- body Transform은 보간된 렌더 위치일 수 있어, 자체 Collider의 상대 위치를 native Rigidbody.position에 맞춰 계산한다.
- Box 하단은 발판 상단과 높이가 맞고 X/Z 직사각형이 겹쳐야 한다. Capsule/Sphere는 사각 AABB 전체를 지지 범위로 쓰지 않고, 상단 사각형에서 가장 가까운 점에 대한 실제 하단 구면과 위쪽 법선을 검사한다.
- 허용 접촉 간격은 해당 플레이어/목표 Collider의 contactOffset 합 +0.001m이다. 원본과의 깊은 침투는 ComputePenetration으로 거부한다. 둥근 하단의 법선은 기존 GroundContactRules.IsSupportNormal을 재사용한다.
- 최소 하나의 실제 자체 형상이 상단에서 지지 가능해야 한다. 선택 원본의 다른 Collider가 대신 받쳐 주거나 하단/다른 지형이 있다는 이유로 승인하지 않는다.

명시 깊이가 원본 Box 범위 밖이거나 플레이어 크기/오프셋 때문에 발이 지지되지 않으면 OutsideSupport다. X/Y/Z를 임의로 밀거나 발판 높이에 맞춰 Y를 수정하지 않는다.

### 중첩 분석

같은 PhysicsScene에서 목표 플레이어 형상의 Bounds로 후보 Collider를 수집한 후 `Physics.ComputePenetration`에 목표 pose를 전달해 실제 겹침을 확인한다. 이 API는 Collider를 실제로 옮기지 않고 다른 pose를 검사할 수 있다. [Unity 6000.7 ComputePenetration 문서](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/physics/computepenetration)를 참고한다.

자체 Rigidbody와 목표 지지 Collider는 일반 중첩 목록에서 제외하고, 중복은 제거한 뒤 기존 계층/Collider 키로 정렬한다. 계산 결과와 적용 직전 재계산 결과에서 목록을 제공한다. 다른 일반 지형과의 겹침은 **목록에 남기고 위치 적용은 허용**한다. collision mask, IgnoreCollision 또는 임시 밀어내기는 적용하지 않는다.

이는 조회 시점의 공간 겹침 정보다. 목록이 비었다고 모든 물리 충돌이 안전하다는 뜻은 아니며, 이동 중인 외부 Collider나 이후 물리 단계의 접촉 결과까지 보장하지 않는다. Task 016에서 예외 대상과 수명 정책을 확정해야 한다.

### Rigidbody 적용 방식과 시점

기존 플레이어 Rigidbody를 그대로 사용한다. 활성 dynamic body와 유효한 Collider가 대상이다. 위치 적용은 명시적인 물리 경계에서 Motor 단계 후, 실제 PhysicsScene 시뮬레이션 전에 호출한다. 자동 스케줄러는 추가하지 않았다. 수동 PhysicsScene 사용자는 Motor 자동 FixedUpdate를 대신하는 수동 단계에서 호출한다.

격리된 테스트 실행기는 DefaultExecutionOrder(100)의 FixedUpdate 경로도 검증한다. 기존 GroundDetector(-100)와 Motor 뒤에서 위치를 적용한다. Runtime 씬에 이 실행기를 배치하거나 기존 E키에 연결하지 않았다.

일반적인 보간 이동용 MovePosition 대신 **Rigidbody.position으로 순간 재배치**한다. Unity 공식 문서도 순간 이동에는 position을 사용하도록 설명한다. [Unity 6000.7 MovePosition 문서](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/rigidbody/moveposition)를 참고한다.

적용 순서는 다음과 같다.

1. 활성 요청과 현재 조건을 재검증한다. 계획의 body 참조, 이전 pose와 현재 pose를 대조하고 목표/지지/중첩을 다시 계산한다.
2. 현재 position, rotation, linearVelocity, angularVelocity, constraints, sleep 상태를 보관한다. 새 계산의 원본/깊이/목표 표현/목표 위치도 계획과 일치해야 한다.
3. 이미 있던 FreezePositionX만 잠시 해제한다. body.position과 원래 rotation을 기록하고 **Rigidbody.PublishTransform()**으로 native pose를 게시한다.
4. 기존 constraints를 복원한 뒤 기존 linearVelocity/angularVelocity를 그대로 다시 기록한다. interpolation, useGravity, 이동 모드와 입력 기준은 변경하지 않는다.
5. native position, 두 속도 벡터와 constraints를 확인한다. 결과는 PositionApplied이며 차원 성공 통지는 발생시키지 않는다.

Transform.position은 직접 쓰지 않는다. Runtime에서 전역 Physics.SyncTransforms도 호출하지 않는다. 외부에서 원본 Transform을 수정한 경우 해당 작성/물리 경계에서 동기화해야 하며, 테스트의 지형 준비 단계는 명시적으로 SyncTransforms를 호출한다. 위치 게시 후 기존 GroundDetector가 과거 접촉의 공간 유효성을 다시 판단하고, 실제 새 접지는 다음 물리 접촉으로만 확인한다. 접지를 강제로 true로 만들지 않는다.

### FreezePositionX 계측과 수정

첫 관련 테스트의 2D→3D 적용이 실패해 별도 격리 Rigidbody에서 순서를 계측했다. Unity 6000.7.0f1에서 X 고정을 해제하고 native position을 -7로 썼지만, Transform이 아직 0인 상태에서 constraints를 복원하자 native position이 0으로 되돌아갔다. PublishTransform 후 X 고정을 복원한 경우 -5를 유지했고 다음 PhysicsScene.Simulate 뒤에도 -5였다.

[TeleportInspection.json](../Logs/Task015/TeleportInspection.json)에 각 단계의 native position, Transform, constraints와 velocity를 남겼다. 확인용 코드는 Git 제외 Logs 경로에만 있으며 Runtime 진단 로그나 탐지 코드를 추가하지 않았다. 적용과 롤백 모두 동일한 게시/제약 복원 순서를 사용한다. 실제 기존 X 고정 상태로 위치 적용 → 물리 단계 → 롤백 → 물리 단계의 재현 테스트도 포함한다.

### 속도 보존과 복구 범위

위치 배치 자체는 **linearVelocity의 X/Y/Z 전체와 angularVelocity**를 보존한다. 수평 속력/방향이나 Y 속도를 새 차원 기준으로 재해석하지 않는다. 2D Z축 이동의 3D 카메라 변환, 3D 수평 속도의 2D Z축 변환과 입력 방향은 Task 017의 책임이다.

적용 도중 쓰기/확인 실패는 즉시 보관 pose/속도로 롤백하고 ApplyFailed 또는 RestoreFailed를 반환한다. 정상 적용 이후에도 스냅샷은 미완료 전체 전환의 취소/실패 복구를 위해 열린 상태로 남는다. `RollbackAtPhysicsStep(id)`는 같은 요청에 대해서만 원래 pose, 속도 및 constraints를 복구하고 원래 잠들어 있었다면 Sleep도 복원한다.

계산 후 원본 비활성/파괴, 생성기 정리, 접지 상실, 플레이어 이동/형상 변경 등은 적용 전 재검증에서 거부한다. 이미 적용했거나 더 오래된 ID의 계획을 다시 적용하지 않으며 이전 ID의 롤백은 새 요청에 영향을 주지 않는다.

실행 주체는 실패/취소/OnDisable에서 위치 적용기를 롤백해야 한다. 테스트 실행기는 실패와 취소를 Controller에 통지하기 전에 복구한다. 일반 플레이어 GameObject 파괴에서는 Controller의 OnDisable 취소가 body 파괴보다 먼저 복구를 수행하는 실제 수명도 검증했다. body가 이미 없거나 비활성/kinematic이면 복구할 수 없으므로 RestoreFailed를 노출한다. 이때 복구 스냅샷을 성공한 것으로 폐기하지 않는다.

복구 범위는 위치 단계가 보관한 Rigidbody pose/속도/constraints/sleep다. 질량, 외부 시스템의 속도 변경, 이미 진행한 충돌 해결, GroundDetector 접촉 이력, 코요테/점프 버퍼, 카메라나 물리 표현을 과거로 되돌리는 기능은 없다. 정상 취소는 다음 물리 실행 전에 수행하는 계약이며, 이미 물리를 진행했다면 원래 pose/속도 복구 뒤 새 실제 접촉을 다시 받아야 한다.

### 실행 인터페이스 연결과 현재 제한

기존 IDimensionTransitionExecutor의 BeginTransition에서 위치 적용기를 구성하고 활성 요청을 계산할 수 있다. 위치 적용기는 전체 전환의 Succeeded 콜백을 보유하거나 호출하지 않는다. 테스트 실행기만 기존 인터페이스를 구현하며 PositionApplied 후에도 Controller는 **원래 차원 및 Transitioning**을 유지한다. 실패/취소 시 롤백하고 Ready로 복귀한다.

완료할 수 없는 현재 위치 단계를 정상 게임 전환으로 자동 노출하지 않았다. 저장된 Prototype_Bootstrap/Prototype_Projection2D, InputReader, PlayerMotor, GroundDetector, 원본 Transform/Collider, 기존 테스트의 기대값은 변경하지 않았다. 기존 문서의 좌표/접지/속도 설명과 실제 코드를 대조했으며 새 규약 불일치는 발견하지 않았다. 위 Task 014의 "위치 이동 없음"은 당시 범위이며 Task 015의 격리된 위치 처리 추가와 구분한다.

Task 016에서는 다음을 연결해야 한다.

- 위치/속도 스냅샷과 함께 원본/투영 충돌 표현 및 접촉 갱신을 하나의 실행 주체가 물리 경계에서 조율
- 계산/적용 시 받은 일반 중첩 목록을 토대로 임시 충돌 예외 적용 및 완전 이탈 후 복구
- 단계별 실패/취소 시 충돌 상태까지 포함한 전체 롤백
- 기존 "같은 접촉 유지" 완료 검증을 실제 목표 표현의 검증/커밋 계약으로 확장한 뒤에만 Controller에 전체 성공 통지

Task 017은 카메라와 최종 이동/속도 방향 변환을 담당한다. 범용 Physics Coordinator, 실제 충돌 모드 전환과 충돌 무시는 이번에 구현하지 않았다.

### Task 015 테스트

신규 EditMode는 25개, PlayMode는 18개다. EditMode는 정렬 좌표/결정성, 개별 원본 Collider, 명시 깊이 범위, 생성 형상 최신성, 실제 플레이어 형상과 비유한 입력을 검증한다. PlayMode는 실제 접지에서 승인된 요청을 사용해 양방향 Rigidbody 배치, 전체 속도와 interpolation/constraints 보존, 생명주기, 중복/오래된 적용 및 롤백, 일반 중첩, FixedUpdate 경로와 X 고정 물리 재현을 검증한다.

2D→3D의 원본 A=-7, B=+5, 3D→2D의 시작 X=-5와 +6을 검증하며 각각 목표 X=-7/+5 및 0, Y/Z 보존을 확인한다. 이는 위치 배치 성공의 검증이며 완전한 차원 전환 성공이 아니다. 사람의 직접 조작, 실제 빌드/다른 플랫폼, 회전/비정형 지형과 임의 플레이어 형상은 미검증이다. 네이티브 쓰기 예외를 강제로 주입한 테스트는 없고, 위치 적용 후 실행 실패와 취소의 실제 롤백을 검증한다.

최종 신규 관련 실행은 **43/43 통과**, 실패/건너뜀/불확정 0개다. 실행 ID는 `e6e27e9b1c6f489a9b7f61d827677e93`, 상세 결과는 [Task015/FocusedResults.json](../Logs/Task015/FocusedResults.json)이다.

최종 전체 실행은 **563/563 통과**, 실패/건너뜀/불확정 0개다. EditMode 및 PlayMode를 `test run --mode all --async-tests true`로 함께 실행했다. 실행 ID는 `3f8e824f9f8647f0b6a8ca66e47f8f17`, 소요 시간은 약 50.98초다. [Task015/FullFinalResults.json](../Logs/Task015/FullFinalResults.json)에 전체 결과를 보존했다.

| 구분 | 기존 | 신규 | 최종 통과 |
| --- | ---: | ---: | ---: |
| 전체 | 520 | 43 | 563 |
| 신규 EditMode | — | 25 | 25 |
| 신규 PlayMode | — | 18 | 18 |

Task 014 저장 결과와 이름을 대조해 기존 520개 모두 통과, 누락 0개, 회귀 실패 0개를 확인했다. [Task015/RegressionComparison.json](../Logs/Task015/RegressionComparison.json)에 대조 결과가 있다. 기존 테스트의 이름/기대값을 변경하지 않았다. 개발 중 첫 관련 실행의 10개 실패 중 위치 적용 실패는 위 PublishTransform 순서 수정으로 해결했다. 이후 파괴 수명 테스트 1개는 정상 OnDisable 취소가 이미 복구를 마친 실제 순서에 맞춰 복구 성공과 중복 복구 차단을 확인하도록 수정했다.

최종 Unity Console은 **오류 0개, 경고 0개**, `compilationFailed=false`, 컴파일 진행 없음이다. Console을 수동으로 비우지 않았다. [Task015/ConsoleFinal.json](../Logs/Task015/ConsoleFinal.json)을 보존했다.

최종 Editor는 PlayMode 정지, sceneDirty=false, autoTick=false, runInBackground=false로 시작 상태를 유지/복원했다. [Task015/EditorFinal.json](../Logs/Task015/EditorFinal.json)을 참고한다. 테스트 임시 씬은 남지 않았다. `git diff --check`를 통과했으며 변경한 기존 추적 파일은 Controller/Session/전환 결과 정의 및 이 문서뿐이다. 새 위치 처리/테스트 소스와 .meta 외의 파일을 추가하지 않았다. 로컬 Logs 증거는 기존 Git 제외 경로다. 브랜치 `feature/dimension-controller`와 시작 HEAD `0dfb9ea7b34ff25ed8dc75a7ea76112474df6850`를 유지했으며 Git 기록 변경은 수행하지 않았다.

## Task 016 — 실제 물리 차원 전환 및 중첩 예외

Task 014~015 이력은 위에 보존한다. 이제 실제 실행 주체가 위치 배치와 충돌 필터, 이동 모드 및 새 접촉 확인을 조율한다. **Succeeded는 이 단계의 물리 전환 성공이다. 카메라 연출과 최종 입력/속도 방향 변환까지 완료했다는 뜻은 아니다.**

### 구성과 책임

| 구성 요소 | 책임 |
| --- | --- |
| `DimensionController` / `DimensionTransitionSession` | 기존 차원/요청/진행 상태 소유. 성공 검증과 물리 롤백 완료 확인 |
| [DimensionPhysicsTransition.cs](../Assets/_DimensionTraveler/Scripts/Dimension/DimensionPhysicsTransition.cs) | 실제 실행 주체. 기존 위치 계산/배치, Collider 모드, Motor 모드, 접지 재수집과 커밋 조율 |
| [DimensionOverlapExceptions.cs](../Assets/_DimensionTraveler/Scripts/Dimension/DimensionOverlapExceptions.cs) | 이 플레이어의 개별 Collider 쌍에 대한 무시 소유권과 이탈/비활성화/정리 |
| [ProjectionPlayerCollisionMode.cs](../Assets/_DimensionTraveler/Scripts/World/ProjectionPlayerCollisionMode.cs) | Task 012에서 추출한 플레이어 Collider 필터 계산/스냅샷/복원과 목표 차원의 접촉 대상 선택 |
| 기존 Position Calculator / Placement | 기하 검증과 Rigidbody 배치/복구 재사용. 실제 커밋 때만 내부 위치 스냅샷 종료 |
| 기존 GroundDetector | 실제 충돌 접촉만으로 접지 판단. 무시된 쌍의 과거 접촉 캐시 제외 |
| 기존 PlayerMotor | 기존 수치와 계산 유지. 전환 대기 단계에서 물리 계산만 잠시 중단 |

새로운 차원 상태 기계, 이벤트 버스 또는 범용 Physics Coordinator는 만들지 않았다. 위치 독립 검증용 PositionOnlyDimensionExecutor도 테스트 어셈블리에 유지한다.

### 초기 구성 및 사용 범위

Controller의 실행 주체를 Inspector에 지정하거나 같은 플레이어의 DimensionPhysicsTransition을 자동 선택한다. 실행 주체의 projectionGenerator는 Awake 전에 연결한다. 초기 2D 스폰은 X=0이어야 하며 생성기는 활성 상태이고 같은 PhysicsScene에 있어야 한다. 잘못된 초기 구성은 실행 가능 상태로 만들지 않고 LastFailure로 확인할 수 있다. 런타임에서 실행 구성 요소를 제거/교체하는 API는 제공하지 않는다.

초기 CurrentDimension에 맞춰 플레이어별 충돌 필터, 기존 Motor 모드와 GroundGeometryMode를 설정한다. 같은 플레이어를 ProjectionPlayground와 실제 실행 주체가 동시에 설정하면 안 된다. 새 개발 씬에서는 기존 개발용 설정 컴포넌트를 제거했고 두 원래 씬은 수정하지 않았다.

지원 지형은 기존과 같은 정적 비회전 BoxCollider다. 플레이어는 Task 015가 지원하는 Y 방향 Capsule, Box, Sphere와 이들의 복합 Collider를 사용한다. 동적 일반 지형/다른 캐릭터를 임시 지형 예외 대상으로 삼지 않는다. 회전/비정형 플레이어, 여러 생성기가 중첩되는 월드와 런타임 Rigidbody 교체는 현재 지원 계약 밖이다.

### 플레이어별 충돌 모드

| 모드 | 플레이어 includeLayers | excludeLayers | GroundDetector | Motor |
| --- | --- | --- | --- | --- |
| 3D | 0 | WorldProjection | Original | ThreeD |
| 2D | WorldProjection | WorldProjection 외 모두 | Projected + 명시 생성기 | TwoD, X=0 고정 |

같은 Rigidbody에 속한 자식 Collider도 포함하며 다른 Rigidbody에 속한 자식은 변경하지 않는다. 전역 Physics Layer 충돌 행렬과 원본 지형의 Transform/Collider 설정은 변경하지 않는다. ProjectionPlayground는 같은 필터 유틸리티의 기존 기본값을 재사용하므로 이전 개발용 설정 동작을 유지한다.

실제 플레이어가 살아 있는 동안 생성기에 충돌 사용권을 보유한다. 한 플레이어가 3D가 되었다고 생성기의 표현 전체를 끄지 않는다. 3D 플레이어는 자신의 필터로 표현을 제외하고 다른 2D 플레이어는 계속 사용한다. 마지막 사용권 해제 시 처음의 생성기 충돌 상태를 복원한다. 사용권이 있는 동안 SetProjectionCollisionsEnabled(false)는 거부하며, 생성기 컴포넌트 재활성화 시 사용권이 남아 있으면 표현 충돌도 다시 켠다.

ProjectionContactFilter의 내부 모서리 보정은 기존 등록 API로 연결한다. 2D일 때 플레이어를 등록하고 3D 성공 확정 후 자신의 등록만 해제한다. 이 보정 로직 자체는 변경하지 않았다. 실행 주체 비활성화는 진행 중 요청을 복구하고 새 요청을 막지만 마지막 확정 물리 모드/사용권은 살아 있는 컴포넌트의 수명 동안 유지한다. 플레이어 종료/파괴 시 등록과 사용권을 정리한다.

### FixedUpdate 경계와 성공 확정

자동 물리 순서는 GroundDetector(-100), 기존 Motor(기본 순서), 예외 수명 갱신(90), 실제 전환 실행(100), Unity 물리 및 접촉 콜백이다. Runtime 코드가 Physics.Simulate를 직접 실행하지 않는다. 수동 PhysicsScene 테스트는 AutomaticPhysicsSteps를 끄고 같은 순서를 명시적으로 호출한다.

1. InputReader의 기존 E 누름 또는 RequestTransition으로 요청을 승인한다. BeginTransition은 요청/콜백을 보관하며 즉시 물리를 바꾸지 않는다.
2. 다음 실행 경계에서 기존 ValidateActiveTransition과 Position Calculator를 호출한다. 공중/점프/무효 원본으로 바뀌었다면 위치를 쓰지 않고 실패한다.
3. 원래 플레이어 Collider 필터, GroundGeometryMode/생성기, Motor 모드를 보관한다. Position Placement가 위치/선속도/각속도/constraints 스냅샷을 담당한다.
4. 이번 요청의 실제 목표 중첩 쌍만 등록한다. 이후 위치 배치 → 생성 표현 준비 확인 → 플레이어 충돌 필터 → Motor 모드와 X 제약 → GroundDetector.ConfigureGeometry를 같은 호출 안에서 처리한다.
5. 이 호출이 끝나기 전에 모든 대상 물리 설정이 일치한다. 아직 CurrentDimension은 원래 값이고 Transitioning이다. Motor의 Simulate만 잠시 중단하며 입력 수집/버퍼는 기존 경로로 유지한다.
6. Unity가 새 차원에서 실제 물리를 실행하고 접촉을 전달한다. 이전 차원의 contacts/retainedSupport/Probe를 새 접지로 사용하지 않는다.
7. 다음 실행 경계에서 목표 위치의 X, 모든 자체 Collider 필터, 이동 모드, 제약, 원본 데이터, 필요한 예외와 **계획된 목표 발판의 실제 접촉**을 확인한다. Task 016-B부터 대표 SupportSurface의 동일성을 요구하지 않고, 계획에 기록한 원본/목표 Collider 쌍 중 현재 유효한 실제 지지 접촉을 검증한다. 원본 ID/Identity/깊이와 정확한 Collider 매핑은 계속 검증한다. 다중 Collider의 허용 범위는 아래 Task 016-B 절에 정의한다.
8. 검증 성공 후에만 위치 스냅샷을 커밋하고 Controller의 차원을 갱신한다. 성공 시점부터 기존 0.15초 쿨다운을 시작한다. Motor를 재개하고 이전 차원의 불필요한 예외는 다음 수명 갱신에서 정리한다.

접촉 대기는 Inspector의 contactWaitSteps(기본 8) 물리 단계로 제한한다. 실제 접촉이 아직 없으면 접지를 true로 만들지 않는다. 제한까지 검증되지 않으면 실패/복구한다. 이전 차원의 접촉을 읽어서 바로 성공시키지 않는다.

### 실행 계약과 원자성

기존 IDimensionTransitionExecutor는 유지했다. 실제 실행 주체만 추가 계약 IDimensionTransitionTransaction을 구현한다.

- ValidateCompletion: 같은 이전 접촉 유지 대신 위의 목표 물리/실제 접촉 조건을 검증한다.
- TryCommit: 검증이 끝난 현재 요청의 위치 스냅샷을 종료한다.
- TryRollback: 이번 요청의 위치와 물리 상태 복구 완료 여부를 반환한다.

기존 테스트용 실행 주체에는 Task 014의 동일 접촉 완료 규칙을 그대로 적용한다. 실제 실행 주체에만 목표 차원의 접촉 검증을 사용한다. 오래된 ID/완료/취소는 현재 요청을 커밋하거나 복구할 수 없다.

Session은 물리 롤백이 false이면 실패/취소 의도를 보관하고 Transitioning을 유지한다. 복구가 끝나기 전에 Ready나 실패 완료로 노출하지 않는다. 다음 Tick에서 재시도하며, 테스트에서는 body가 외부에서 kinematic으로 바뀐 상태에서는 대기하고 dynamic으로 돌아온 뒤에만 복구 완료하는 것을 확인했다.

### 중첩 감지와 정상 지지 보호

Task 015의 Bounds 후보 조회 및 실제 ComputePenetration 결과를 재사용하고, DimensionPositionPlan에 읽기 전용 OverlapPairs를 추가했다. 각 값은 실제로 겹친 Player Collider와 Terrain Collider다. Bounds만 겹친 Capsule 모서리는 등록하지 않는다.

목표 차원에서 충돌할 정적 지형만 고른다. Trigger, 비활성 Collider, 자기 Rigidbody, 다른 캐릭터 및 목표 차원에서 충돌하지 않는 표현은 제외한다. 레이어 충돌 행렬을 읽되 변경하지 않으며, 자체/상대 include/exclude와 우선순위를 고려한다.

선택한 정상 목표 지지 Collider는 예외 목록에서 제외한다. 같은 Identity의 다른 Collider까지 일괄 보호하지 않는다. 선택한 정상 발판과 깊게 관통하는 배치는 Task 015의 상단 지지 검증이 거부한다. 지지 B를 무시해서 C 중첩을 해결하거나, 좌표를 임의로 밀어내지 않는다.

### 쌍별 소유권과 이탈 복원

Physics.IgnoreCollision은 개별 Player Collider ↔ Terrain Collider에만 적용한다. Unity의 [IgnoreCollision API](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/physics/ignorecollision)를 사용하며 전체 지형이나 다른 플레이어의 Collider를 비활성화하지 않는다.

- 같은 쌍은 한 번만 소유한다. 원래 IgnoreCollision=true였으면 다른 소유자의 상태로 보고 새 소유권을 만들거나 나중에 false로 덮어쓰지 않는다.
- 새 쌍에는 최초 등록 요청 ID를 남긴다. 실패/취소 시 해당 ID로 새로 만든 쌍만 해제한다. 과거 성공 요청의 쌍은 남긴다.
- 전환 중에는 과거 쌍의 소유권을 잠시 유지한다. 새 위치에서 일시적으로 분리되었다는 이유로 제거했다가 롤백 후 놓치는 것을 방지한다.
- 성공 후 현재 차원에서 더 이상 충돌하지 않을 쌍은 정리한다. 여전히 필요한 쌍은 시간 제한 없이 유지한다.
- 물리 경계마다 각 쌍의 native Collider pose에서 ComputePenetration을 다시 확인한다. 양의 침투가 남아 있으면 계속 무시하고, 실제 겹침이 없어지면 소유한 false 상태를 복원한다. 타이머나 Bounds만으로 복원하지 않는다.
- 개별 Collider 비활성 중에는 기록을 유지하고 재활성화 후 겹침이 남으면 native 무시 상태를 재확인/재적용한다. 파괴된 참조는 제거한다.
- 플레이어/예외 구성 요소 비활성화 시 native 무시는 해제한다. 재활성화용 메타데이터만 보관하며 여전히 겹친 자기 소유 쌍을 다시 등록한다. 파괴 시 메타데이터도 정리한다.

동일 쌍에 다른 시스템이 소유 기간 중 직접 true/false를 다시 쓰는 것은 bool API만으로 구분할 수 없다. 외부 시스템은 이 플레이어의 소유 쌍과 생성 표현 필터를 직접 덮어쓰지 않아야 한다. 기존에 true였던 외부 상태는 보존하며, 외부 소유자의 Collider 재활성화 정책까지 대신 관리하지는 않는다.

### Unity 6000.7 우선순위 계측

기존 개발용/생성 표현의 layerOverridePriority=64 기록과 setter/getter의 허용 범위는 맞았다. 그러나 6000.7.0f1 Windows 실제 접촉에서는 **64가 0~63보다 낮은 순위로 동작**했다. 64를 정상 최상위로 간주하면 충돌하지 않는 일반 지형을 예외로 등록하거나, 상대 include 설정이 2D의 원본 제외를 뒤집을 수 있었다.

별도 로컬 PhysicsScene에서 정상 충돌 대조군을 포함해 실제 이동/침투와 우선순위를 비교했다. [OverrideRangeInspection.json](../Logs/Task016/OverrideRangeInspection.json)에 playing=true인 각 조건과 결과를 보존했다. Collider는 64를 읽어도 실제 충돌은 그보다 낮은 값에 의해 결정될 수 있었고, 63은 정상 우선순위를 보였다.

실제 전환 플레이어는 RuntimePriority=63을 사용한다. 기존 Prototype의 ProjectionPlayground 기본값과 생성 표현의 64는 유지해 Task 001~015 동작을 보존한다. 목표 충돌 판정도 이 엔진의 64 동작을 반영한다. 63과 충돌하는 같은 우선순위의 상반된 상대 override는 접촉하지 않는 것으로 처리한다. 설정값을 읽는 단위 검사뿐 아니라 native 물리 반응과 예외 개수까지 대조했다.

이 경계값 처리는 현재 Unity/Windows에서 실측한 호환 규칙이다. 엔진 버전이나 플랫폼 변경 시 다시 검증해야 한다. 전역 Layer 충돌 행렬은 계측과 구현 모두 변경하지 않았다.

### GroundDetector 및 속도 정책

ConfigureGeometry는 개발용 설정뿐 아니라 실제 실행 주체의 접촉 초기화에도 사용한다. Mode 변경은 캐시를 비우고 body를 깨운다. GroundDetector의 법선 0.65, 상승 속도 0.1, 13개 샘플, 지지율 및 15%포인트 히스테리시스는 유지한다. 실제로 무시 중인 쌍의 과거 접촉만 새 접지 후보에서 제외한다.

Motor의 최대 속도/가감속, 점프 높이, 코요테 0.10초와 버퍼 0.10초는 변경하지 않았다. 전환 동안 물리 계산을 잠시 중단하며 입력 수집은 계속한다. 성공 후 기존 TwoD/ThreeD 모드를 재개한다.

위치 배치는 기존 선속도/각속도를 보존한다. 이번 최소 축 정책은 2D 진입 시 **X 속도만 0으로 하고 Y/Z와 각속도는 유지**하는 것이다. X 고정과 양립하지 않는 깊이 속도를 없애며 수평 속도를 증폭하지 않는다. 3D 복귀는 기존 월드 벡터와 카메라 기준 Motor를 사용한다. 수평 속력의 보존/재해석과 최종 카메라 기준 방향은 Task 017에서 확정한다.

### 실패, 취소 및 복구 범위

위치 계산 실패, 원본/표현 제거, 생성기 비활성화, 예외 등록 서비스 중단, 잘못된 충돌 필터, 접촉 검증 실패, 취소와 실행 주체 비활성화를 검증했다. 정상 복구는 position/rotation, linearVelocity, angularVelocity, constraints, 이전 Motor 모드, 플레이어 Collider 필터, GroundGeometryMode/생성기 및 이번 요청의 예외를 되돌린다. 잠시 새로 등록한 접촉 보정도 해제한다.

기존 성공 요청의 예외나 다른 시스템의 ignore 상태를 무조건 해제하지 않는다. 복구 후 과거 접촉을 복제하지 않고 실제 물리를 통해 접지를 다시 받는다. 삭제된 외부 지형을 재생성하거나 이미 진행한 충돌 해결/시간을 역행하는 기능은 없다. 복구한 물리 설정이 일관되어도 접촉이 재수집되기 전에는 실제 접지=false일 수 있다.

다른 시스템이 Rigidbody를 kinematic으로 바꿔 복구할 수 없으면 Transitioning과 Motor 중단을 유지하며 복구 가능해질 때까지 기다린다. 이 상태를 Ready로 가장하지 않는다. 초기 refs는 Awake 전에 구성하고, 활성 플레이어에서 실행 구성 요소를 런타임 제거/교체하는 사용은 지원하지 않는다.

### 실제 개발 씬 확인 방법

[Prototype_DimensionTransition.unity](../Assets/_DimensionTraveler/Scenes/Prototype_DimensionTransition.unity)는 기존 Prototype_Projection2D를 복사한 별도 씬이다. 원래 두 씬과 Build Settings는 유지했다. 기존 InputReader와 카메라/조명을 재사용하고 실제 실행 주체를 연결했다. 초기 스폰은 2D의 (0, 2.5, -3.5), 원본 A 깊이는 -5다. A의 3D 목표 위치에 일반 지형 C를 추가했다.

1. 이 씬을 열고 Play한다. 착지 후 E로 원본 A 깊이 -5에 진입한다. 중첩 C만 무시하며 정상 A 발판은 유지한다.
2. 기존 카메라 기준 WASD로 C를 완전히 벗어난 뒤 재접근하면 정상 벽 충돌을 확인할 수 있다.
3. 쿨다운 후 E로 X=0의 2D로 복귀한다. Space로 점프 중 E는 거부된다.
4. 2D에서 D로 B까지 이동한 뒤 E를 누르면 현재 B의 원본 깊이 +5로 진입한다. 쿨다운이 끝나도 E를 계속 누르는 것만으로 반복 전환하지 않는다.

자동화는 저장 씬을 로드해 가상 Keyboard의 E/D/Space를 실제 InputReader에 전달하고, 자동 Update/FixedUpdate/Unity 물리로 위의 A 전환, 2D 복귀, 공중 거부, B 이동 및 +5 복귀를 확인한다. 별도 로컬 PhysicsScene 테스트는 C 이탈 후 충돌 복원과 재접근, 반복 전환 및 실패 경계를 검증한다. **자동화된 Editor PlayMode 검증이며 사람이 직접 하드웨어를 조작한 검증은 아니다.**

### Task 016 검증과 남은 범위

신규 테스트는 EditMode의 DimensionPhysicsRulesTests와 PlayMode의 DimensionPhysicsTransitionTests / DimensionPhysicsSceneTests다. 콜백 부분 순서를 가정하지 않고, 완료한 실제 시뮬레이션의 GroundState와 물리 상태를 검사한다. 공유 생성기의 두 플레이어와 Collider 재활성화도 포함한다. 최종 실행 결과는 아래에 기록한다.

현재 카메라 전환/연출, 최종 입력과 수평 속도 방향 변환, 범용 Physics Coordinator는 없다. 실제 빌드/다른 플랫폼, 장시간/다중 생성기, 런타임 Rigidbody 교체, 모든 Domain/Scene Reload 조합은 검증하지 않았다. 삭제된 지형은 원상 복구할 수 없으며 외부 시스템의 동시 필터 쓰기는 소유권 계약 밖이다. 현재 버전/지원 형상 범위에서 물리 전환이 검증된 뒤 Task 017의 카메라 및 방향 정책을 연결한다.

최종 관련 실행은 **40/40 통과**다. EditMode 13개, PlayMode 27개이며 실패/건너뜀/불확정 0개다. 실행 ID `3da95e1173c2449eb9fa8207b14bd428`, 상세 결과는 [Task016/FocusedResults.json](../Logs/Task016/FocusedResults.json)이다.

최종 전체 실행은 **603/603 통과**, 실패/건너뜀/불확정 0개다. EditMode와 PlayMode를 `test run --mode all --async-tests true`로 함께 실행했다. 실행 ID `3a5a6b74c0734c0c8389f03da28e43c1`, 소요 시간 약 50.30초다. [Task016/FullFinalResults.json](../Logs/Task016/FullFinalResults.json)에 모든 결과를 보존했다.

| 구분 | 기존 | 신규 | 최종 통과 |
| --- | ---: | ---: | ---: |
| 전체 | 563 | 40 | 603 |
| 신규 EditMode | — | 13 | 13 |
| 신규 PlayMode | — | 27 | 27 |

Task 015 저장 결과와 이름을 대조해 기존 563개 모두 통과, 누락/회귀 실패 0개를 확인했다. [RegressionComparison.json](../Logs/Task016/RegressionComparison.json)이 근거다. 기존 테스트 소스/기대값은 변경하지 않았다. 개발 중 새 저장 씬의 공중 거부 검사 1건은 직전 성공의 쿨다운이 남아 있던 테스트 조건을 분리했다. 레이어 우선순위 대조 1건은 위의 실제 64 경계값 계측과 실제 전환 전용 63 적용으로 해결했다.

최종 Unity Console은 **오류 0개, 경고 0개**, compilationFailed=false, 컴파일 진행 없음이다. [ConsoleFinal.json](../Logs/Task016/ConsoleFinal.json)을 보존했으며 Console을 수동으로 비우지 않았다. 씬 작성 스크립트의 초기 obsolete API 진단은 새 API로 정리했고 최종 compile-only 진단은 0개다. 이 스크립트는 Git 제외 Logs에만 있다.

최종 Editor는 PlayMode 정지, sceneDirty=false, autoTick=false, runInBackground=false로 시작 상태를 복원했다. [EditorFinal.json](../Logs/Task016/EditorFinal.json)과 [FinalResources.json](../Logs/Task016/FinalResources.json)에 복원된 Prototype_Projection2D 씬, 로드된 실제 전환 실행 주체 0개, 소유 예외 0개, 생성 Link 0개를 기록했다. 테스트 임시 씬도 남지 않았다.

`git diff --check`를 통과했다. 기존 두 Prototype 씬, InputReader, 입력 자산, 이동/점프 수치, 접지 수치 및 ProjectSettings는 유지했다. 변경 목록은 [FinalChangeAudit.json](../Logs/Task016/FinalChangeAudit.json)에 기록한다. 시작 브랜치 feature/dimension-controller와 HEAD `bd125294982b2036f47198e0087dfe34a2401530`를 유지했으며 Git 기록 변경은 수행하지 않았다. 로그 증거는 기존 Git 제외 로컬 경로다.

현재 Unity/Windows 및 지원하는 정적 Box 범위에서 **Task 016 물리 전환 검증 완료, Task 017 진행 가능**이다. 다음 단계는 카메라 전환, 기존 카메라 기준 입력의 최종 연결과 수평 속도 방향 재해석을 확정하고, 이번 물리 트랜잭션의 성공/복구 계약을 유지하면서 연결하는 것이다.

## Task 016-B — 경계 전환 완료 조건 수정

위 Task 014~016의 결과는 각 작업 당시 기록이다. Task 016-A의 결함 재현과 원본 측정은 [Task016A_DimensionBoundaryDiagnosis.md](Task016A_DimensionBoundaryDiagnosis.md) 및 `Logs/Task016A/`에 그대로 보존했다. Task 016-B 결과와 trace는 별도 `Logs/Task016B/`에 저장한다.

### 원인과 문서/구현 차이

Task 016 문서는 목표 발판의 실제 접촉을 확인한다고 설명했지만, 당시 `ValidateCompletion` 구현은 **대표 `ground.SupportSurface`의 Collider, SourceCollider, SourceIdentity와 Id가 계획의 단일 목표와 동일**해야 통과했다. 목표 발판 자체의 유효 접촉과 대표 발판 선택을 구분하지 않은 더 엄격한 구현이었다.

A/B 경계에서 원본 B의 투영 접촉을 유지해도 대표는 A, B/C 경계에서 원본 C의 투영 접촉을 유지해도 대표는 B가 된다. ConfigureGeometry 후 새 후보에 기존 선택 규칙을 적용한 정상 결과다. 기존 구현은 이를 SupportChanged로 8회 거부한 뒤 ExecutionFailed 및 롤백했다. **2D→3D 결함은 Task 016-A에서 미재현**이었으며 이번에도 기존 정상 경로의 회귀로 검증한다.

### 현재 완료 조건

1. 실행 중 요청 ID, From/Target, 현재 Controller 세션과 적용한 계획이 일치한다.
2. 생성기와 계획 원본이 가용하고, 목표 플레이어 충돌 필터와 Motor 및 GroundGeometryMode가 맞는다.
3. Rigidbody는 동적이고 충돌이 활성이다. 위치, 선속도와 각속도가 유한하며 X는 목표 평면/원본 깊이에 허용 오차 0.0001m 이내로 맞는다. 제약 전체가 적용 직후의 기대 제약과 일치한다. Y/Z는 실제 물리 이동을 허용하며 최초 좌표에 강제로 고정하지 않는다.
4. 목표 모드의 새로운 실제 접지 `GroundDetector.State.IsGrounded`가 확인된다.
5. 계획의 기본 원본 및 목표 Collider는 여전히 유효하고 원래 Identity, Id, 깊이 및 생성기 매핑에 대응한다.
6. `TargetSupports`에 기록한 원본/목표 쌍 중 하나 이상이 현재도 유효한 매핑을 가지며, 목표 Collider에 `HasCurrentSupportContact`가 true이다.
7. 기존 중첩 쌍의 필요한 native IgnoreCollision도 유지된다.

대표 SupportSurface가 다른 Id를 가진다는 이유만으로 실패시키지 않는다. 대표 발판은 기존 Detector가 선택하고, 전환 완료는 계획된 목표의 실제 접촉을 확인한다. 두 정보는 진단 trace에 각각 남긴다.

### 실제 접촉 조회와 다중 Collider 범위

`GroundDetector.HasCurrentSupportContact(Collider)`는 기존 contacts와 `IsCurrentSupport`를 사용한다. 실제 갱신된 상향 접촉, 현재 법선과 속도, 접촉점 분리, 수명, 활성/Trigger/Layer/geometry/mapping 및 무시 쌍 조건을 재사용한다. SphereCast, 발자국 점수와 대표 선택은 조회의 근거가 아니다. 새 캐시, 상태 갱신, 선택 이력 변경이나 이벤트 발생은 없다. 100회 반복 조회 전후의 시계/이력/캐시 개수/선택/이벤트 불변과 Probe-only/벽/상승/비활성/무시 쌍의 false를 검증했다.

한 Identity는 같은 GameObject의 여러 원본 Collider를 소유할 수 있다. 기존 생성기는 원본 Collider마다 단일 원본에 대응하는 투영 BoxCollider를 만든다. 모호한 다중 원본 표현을 새로 허용하지 않는다.

`DimensionPositionPlan.TargetSupport`는 기존 기본 지지 대상을 유지한다. `TargetSupports`는 계획 계산 시 다음 조건으로 캡처한 읽기 전용 원본/목표 쌍 목록이다.

- 기본 원본과 같은 Identity, Id와 명시적 깊이이다.
- 같은 명시적 생성기에 등록된 현재 가용 원본과 정확한 투영 매핑이다.
- 기존 정적/비회전 Box 지원 범위와 예상 투영 형상을 만족한다.
- **동일한 계획 목표 위치에서** 기존 `SupportsTop` 및 침투 허용 기준으로 플레이어를 지지할 수 있다.

계획 계산의 기존 형상 검사를 같은 함수로 재사용했다. 독립적인 접지 알고리즘을 추가하지 않았다. 먼 형상, 낮은 형상, 벽, 비활성 형상이나 전환 중 새로 생긴 Collider는 Identity가 같아도 목록에 자동 편입되지 않는다. 완료 시 목록 전체의 접촉을 요구하지 않으며 유효한 한 쌍이면 충분하다. 기본 원본/목표 쌍은 계속 유효해야 하므로 기본 원본이나 투영 Collider가 제거되면 다른 계획 후보가 접촉 중이어도 실패한다. 부가 후보 하나의 제거는 다른 유효 계획 접촉이 있는 경우까지 실패시키지는 않는다.

완료 검증은 각 실제 접촉 Collider가 해당 기록의 원본 Collider로 역매핑되는지와 Identity, Id, 깊이까지 확인한다. Collider 한 인스턴스로만 제한하지 않으면서, 같은 Identity라는 이유만으로 무관한 접촉을 허용하지 않는다.

이를 위해 완료 주체와 Detector 조회 외에 `DimensionPositionPlan`과 `DimensionPositionCalculator`를 최소 확장했다. 위치 정렬과 기존 기본 지지 검사, 중첩 예외 등록 규칙은 유지했다.

### 실패 사유와 물리 타이밍

`SupportChanged`는 삭제하지 않았다. 목표 모드에서 실제 접지는 하지만 **현재 유효하게 매핑된 계획 지지 대상에는 접촉하지 않는 경우** 또는 계획 대상의 매핑이 달라진 경우에 유지된다. 전환 적용 전 `ValidateActiveTransition`의 승인 원본 동일성 검사도 유지한다. 실제 접지가 없으면 NotGrounded, 목표 필터/모드/위치/제약이 틀리면 ExecutionFailed, 요청이 종료/취소되었으면 StaleTransition이다. 원본/생성기/기본 표현의 무효화는 기존 가용성 실패 및 복구 경로도 유지한다. 세션이 실패를 최종 통지할 때는 기존처럼 ExecutionFailed이고, `LastFailure`에 실제 검증 사유를 남긴다.

요청 승인 → 다음 FixedUpdate에서 위치 배치와 필터 적용 → 기존 접촉 초기화 → Unity 물리 → 새 실제 접촉 수집 → 대표 선택과 독립적인 목표 접촉 확인 → 다음 실행 경계의 완료 검증 → 성공 커밋 순서다. 적용 직후 접촉 없는 상태는 NotGrounded이고 성공하지 않는다. 첫 완료 물리 단계에서 계획 접촉이 유효하면 Accepted, 다음 실행 경계에서 Succeeded로 확정한다. contactWaitSteps=8과 0.15초 쿨다운은 변경하지 않았다.

목표 접촉 상실, 다른 발판에만 접지, 잘못된 매핑, 원본/표현/Identity 제거와 깊이 변경, 잘못된 물리 상태 및 취소는 실패/복구한다. 위치와 회전, 선속도와 각속도, 제약, 플레이어 필터, Motor와 Detector 모드 및 이번 요청의 예외를 기존 경로로 복구한다. 취소가 유효 접촉 생성 후에 도착해도 성공으로 바꾸지 않는다.

### 재현 전후와 테스트 기대값

| 조건 | Task 016-A | Task 016-B |
| --- | --- | --- |
| A/B, 원본 B, 3D→2D, 정지/계속 이동/반대 입력 | A 대표 선택, SupportChanged, 8회 후 롤백 | A 대표 선택과 B 실제 접촉을 유지하며 성공 |
| B/C, 원본 C, 같은 3조건 | B 대표 선택, SupportChanged, 8회 후 롤백 | B 대표 선택과 C 실제 접촉을 유지하며 성공 |
| 실제 E키 및 자동 물리, 위 두 경계 | 적용 후 롤백 | 성공 |
| A/B/C 선택을 비교한 기존 2D→3D 경계 및 A/B 중앙 양방향 | 성공 | 성공 유지 |
| 공중 요청 | 실행 전 NotGrounded 거부 | 같은 거부 유지 |
| 목표 접촉 없이 다른 원본에만 접지 | 실패 유지 필요 | SupportChanged 후 복구 검증 |
| 동일 Identity의 계획된 다른 Collider만 접촉 | 별도 정의 없음 | 유효 매핑과 실제 접촉이 있으면 성공 |
| 동일 Identity의 먼/낮은 Collider만 접촉 | 별도 정의 없음 | 계획 범위 밖이므로 실패 |

기존 진단 34개 시나리오는 유지했다. `StoredSceneBoundaryCharacterization` 28개는 동작에 맞게 `StoredSceneBoundaryTransitionsSucceedWithPlannedContacts`로 이름을 변경했다. 이 중 기존 결함 재현 6개 기대값만 RolledBackAfterApply에서 Succeeded로 바꿨다. 실제 E키 통합 테스트 1개 안의 두 3D→2D 결과도 실패에서 성공으로 변경했다. 나머지 27개 테스트의 정상 기대값과 Task 016까지 기존 603개 테스트의 소스/기대값은 유지했다.

변경된 경계 검사는 단순 성공뿐 아니라 실제 적용 직후에는 접촉을 기다리고, 새 물리 접촉 후에는 대표 Id가 달라도 계획 접촉이 존재하며 검증이 Accepted인지 확인한다. 불필요한 롤백은 테스트 실패다. Task 016-A의 기존 trace를 덮어쓰지 않는다.

신규 `DimensionTargetContactTests` 28개는 다음을 검증한다.

- 계획된 부가 Collider만 지지하는 양방향 성공과, 같은 Identity의 먼/낮은 형상 거부
- 실제 생성된 목표 접촉을 잃고 다른 원본에만 접지한 경우 및 접촉 전무 상태의 기존 8회 실패/복구
- 기본/부가 원본 또는 투영 Collider 제거, Identity/깊이 변경 및 투영 재바인딩 거부
- 필터, Motor/Detector 모드, X 위치와 깊이/회전 제약 오류 거부
- 새 접촉 뒤 취소, 비영 각속도를 포함한 전체 Rigidbody 스냅샷 복구
- 읽기 전용 조회 불변성, Probe-only 및 벽 접촉 거부, 무시/비활성/상승 조건 유지

테스트 준비 시 안착 직후의 미세 침투가 기존 중첩 규칙에 따라 부가 Collider를 무시하는 조건과, RequireComponent가 있는 기본 Collider 단독 제거 조건을 분리했다. 자연 안착 후 접촉 검증을 수행하고, 의존성이 있는 단일 원본 제거는 GameObject 제거로 검증한다. 초기 준비 실패 trace와 결과도 Task016B 로그에 남겼다. Runtime 중첩 규칙을 바꾸거나 테스트 기대값으로 이 조건을 숨기지 않았다.

### 지원 범위와 검증 결과

정적 비회전 Box, 같은 명시적 생성기/PhysicsScene, 기존 Capsule/Box/Sphere 및 복합 플레이어의 범위를 유지한다. ContactFilter의 내부 경계 보정, GroundDetector의 실제 접지 기준과 이벤트, 13개 샘플, 15%포인트 히스테리시스, 결정적 선택 규칙, 원본 깊이 정렬, Motor 이동/점프 수치, 중첩 예외 및 실패/취소 복구 정책은 변경하지 않았다.

계획에 포함돼도 실제 무시 중인 접촉은 성공 근거가 되지 않는다. 실행 중 지형/생성 표현을 임의로 이동/추가/교체하는 기능은 확장하지 않았다. 완료 후 대표 발판은 기존 규칙의 A 또는 B일 수 있고, 다음 전환은 그 시점의 대표 발판을 기준으로 새 계획을 만든다. 과거 원본을 강제로 유지하지 않는다.

신규 28개 관련 PlayMode 실행은 28/28 통과했다. 전체 회귀 결과와 최종 Console 및 Editor 상태는 아래 최종 검증 기록에 연결한다. 실제 빌드/다른 플랫폼, 사람의 하드웨어 직접 조작, 장시간 및 모든 Domain/Scene Reload 조합은 이번 검증에 포함하지 않았다. Task 017의 카메라와 최종 입력 방향/속도 변환은 구현하지 않았다.

최종 전체 실행은 **665/665 통과**, 실패/건너뜀/불확정 0개, 소요 56.26초다. 실행 ID는 `2234d708fe6a4e8e9bd73402a6ae8fa7`이다. 기존 Task 016 결과와 fullName을 대조해 603/603, Task 016-A의 메서드 이름 변경을 대응시켜 기존 34개 시나리오 34/34, 신규 28/28을 확인했다. 기존 603개 테스트 소스 변경과 시나리오 누락은 모두 0개다. [FullResults.json](../Logs/Task016B/FullResults.json), [RegressionComparison.json](../Logs/Task016B/RegressionComparison.json)에 근거를 저장했다.

기존 진단과 대응하는 trace 37개는 **정상 전환 36건, 실행 전 공중 거부 1건, 불필요한 롤백 0건**이다. 과거 롤백 8건은 모두 첫 완료 물리 단계에서 계획 접촉=true, 대표 A 또는 B, validation=Accepted, waitingSteps=0을 기록하고 다음 실행 경계에서 성공했다. [BeforeAfterCases.json](../Logs/Task016B/BeforeAfterCases.json)과 `Traces/`에 전후 결과 및 각 물리 단계가 있다. 실제 목표 접촉 상실은 8회 검증까지 SupportChanged, 접촉 전무는 NotGrounded로 유지한 뒤 전체 스냅샷을 복구했다. 세부 성공/실패 사례는 [TargetContactResults.json](../Logs/Task016B/TargetContactResults.json)과 `TargetContactTraces/`에 보존했다.

별도 실제 PlayMode 조회에서도 씬 스폰 `(0,1,-3.5)`의 A에서 2D→3D X=-5 성공, 기본 0.15초 쿨다운 경과 후 3D→2D X=0 성공 및 접지를 확인했다. 조회 동안 프레임은 286회 진행했다. [LiveVerification.json](../Logs/Task016B/LiveVerification.json)은 CLI script run으로 실행 중 상태를 읽은 결과이며, Runtime 로깅이나 검증 코드를 추가하지 않았다. 검증용 파일은 Git 제외 Logs에만 있다.

최종 Unity Console의 groundTruth는 **오류 0개, 경고 0개, compilationFailed=false**이다. Pipeline의 보존 버퍼에는 초기 신규 테스트 준비 중 발생한 RequireComponent 제거 오류 1건이 남아 있지만 현재 Editor Console 및 최종 실플레이 조회 구간의 새 오류/경고는 0개다. Console을 수동으로 비우지 않았으며 초기 기록과 [ConsoleFinal.json](../Logs/Task016B/ConsoleFinal.json)을 구분해 보존했다.

최종 Editor는 PlayMode 정지, sceneDirty=false, autoTick=false, runInBackground=false로 복원했다. 원래 `Prototype_DimensionTransition` 씬과 스폰 `(0,2.5,-3.5)`를 유지했고, 활성 요청/소유 중첩 예외/생성 ProjectionColliderLink 잔존은 0개다. [EditorFinal.json](../Logs/Task016B/EditorFinal.json), [FinalResources.json](../Logs/Task016B/FinalResources.json)에 기록했다.

이번 변경은 Runtime 4개(완료 검증, Detector 조회, Plan/Calculator), 기존 진단 테스트, 신규 목표 접촉 테스트 및 meta, 문서 2개다. 씬/ProjectSettings/InputReader/PlayerMotor/SupportSurface/선택기/ContactFilter/중첩 예외/Session과 위치 복구는 시작 해시와 동일하다. Task 016-A 보고서 및 원본 증거 53개 파일도 유지했다. [ChangeAudit.json](../Logs/Task016B/ChangeAudit.json)과 시작 파일 백업 `Logs/Task016B/Before/`를 참고한다. 브랜치 `feature/dimension-controller`와 HEAD `bd125294982b2036f47198e0087dfe34a2401530`을 유지했고 Git 기록은 변경하지 않았다.

현재 지원 범위에서 **Task 016-B 완료, Task 017 진행 가능**이다. 이번에 확인한 3D→2D 경계 결함을 수정했고 2D→3D 정상 경로도 유지했다. Task 016-A에서 미재현이었던 별도의 2D→3D 현상이 모든 조건에서 없다고 단정하지 않으며, 새 재현 조건이 생기면 별도 진단해야 한다. Logs는 Git 제외 로컬 증거이므로 다른 환경에 공유할 때 별도로 보존해야 한다.

## Task 017 — Cinemachine 카메라와 이동 연동

기존 물리 성공/실패/취소와 Task 016-B의 완료 조건 위에 카메라 및 수평 속도 정책을 연결했다. 현재 차원은 여전히 DimensionController만 소유한다. Camera Coordinator는 확정된 CurrentDimension을 관측하며 별도 전환 상태머신이나 쿨다운을 만들지 않는다. 위 Task 기록과 원래 두 Prototype 씬은 보존한다.

### 설치 API와 구성

실제 manifest와 PackageCache의 Cinemachine 버전은 **6.7.0**, 네임스페이스는 `Unity.Cinemachine`이다. `CinemachineCamera`, `CinemachineBrain`, `CinemachinePositionComposer`, `LensSettings`의 설치 소스와 문서를 확인해 사용했다. Input System도 설치된 6.7.0이며 기존 `Player/Look`의 Pointer delta, Gamepad rightStick 및 Joystick 바인딩을 재사용한다. 패키지/입력 자산을 변경하지 않았다.

| 구성 | 역할 |
| --- | --- |
| 기존 Main Camera + CinemachineBrain | 유일한 출력 Camera, LateUpdate에서 Cinemachine 상태 출력 |
| 3D Orbit Camera + Position Composer | 제한 yaw/pitch와 고정 범위 거리, 플레이어 중심 구도와 추적 |
| 2D Side Camera + Position Composer | 정확한 측면 Orthographic 구도와 수평/수직 데드존 |
| 3D Follow Anchor / 2D Plane Follow Anchor | 현재 확정 모드의 렌더링 위치 전달, 미확정 물리 배치 중 동결 |
| Stable Movement Reference | 3D 목표 yaw만 가진 이동 기준, Main Camera Blend와 독립 |
| DimensionCameraCoordinator | 입력 각도, 확정 차원에 따른 Priority, Blend와 소유 설정 수명 |

추적, Damping과 데드존은 Position Composer가 담당한다. Coordinator가 별도의 추적 수식을 구현하지 않는다. 3D에서는 카메라 방향과 Tracking Target의 화면 중앙 구도 및 CameraDistance로 플레이어 중심 회전을 구성한다. Rigidbody 회전은 카메라에서 쓰지 않는다.

### 기본 튜닝과 정확한 2D 구도

| 항목 | 초기값 및 의미 |
| --- | --- |
| 3D yaw / pitch | -90도 / 18도 |
| 수직 회전 범위 | -10 ~ +45도, Inspector 조정 |
| 수평 회전 | 360도 wrap |
| 3D 거리 | 7m, Inspector 범위 4 ~ 10m |
| Pointer 감도 | delta당 0.12도, 프레임 시간 재곱하지 않음 |
| Stick 감도 | 초당 120도, unscaledDeltaTime 적용 |
| 3D Damping | camera-space 각 축 0.25 |
| 2D 방향 | Quaternion.Euler(0,-90,0), forward=-X, right=+Z, up=+Y |
| 2D Lens / 거리 | Orthographic, Size=3.65, X=+7에서 평면 관찰 |
| 2D 데드존 | 화면 너비 0.20, 높이 0.15, 독립 조절 |
| 2D Damping | camera-space 수평/수직 0.35, 깊이 0 |
| Blend | EaseInOut, 기본 0.35초, Inspector 조정 |

2D 활성 추적점은 항상 `(0, player.y, player.z)`다. 플레이어 깊이가 화면 수평 위치나 활성 2D 카메라 깊이로 들어오지 않는다. Pitch, Roll과 Dutch는 0이며 3D 회전 입력은 2D 및 미확정 물리 전환 중에는 무시한다. 데드존과 Damping은 각 Position Composer Inspector에서 조정한다. Hard Limits와 Lookahead는 사용하지 않는다. 거리의 사용자 조작 입력은 추가하지 않았으며 3D 거리 튜닝은 Coordinator Inspector에서 한다.

2D는 요청한 기본 Orthographic을 채택했다. 3D FOV=55도와 2D Size=3.65는 7m 초점 거리의 크기를 근사해 모드 변경 시 주 피사체의 크기 차이를 줄인다. 각 Camera의 비활성 Lens 파라미터도 해당 초점 거리의 화면 크기로 맞춰 기본값이 끼어드는 크기 변화를 방지한다. Cinemachine의 Perspective/Orthographic Lens mode는 수치처럼 연속 보간되지 않고 Blend 중간에 선택된다. 별도 투영 행렬 보간이나 왜곡 효과는 추가하지 않았다.

### 확정 후 Blend와 깊이 Warp

물리 요청 승인 → 기존 배치/충돌 모드 적용 → 새 실제 접촉 → Task 016-B 완료 검증 → 물리 성공 커밋과 CurrentDimension 갱신 → Coordinator의 목표 Camera 선택 → Brain Blend 순서를 유지한다. 카메라 Blend 완료는 논리적 성공 조건이 아니다.

미확정 전환 동안 추적 Anchor를 고정한다. 목표 위치에 잠시 배치되었다가 실패/취소되어도 우선순위나 확정 시점을 먼저 바꾸지 않는다. 성공이 확정된 순간에는 출발 Shot에 깊이 이동을 반영하고 `CinemachineCamera.OnTargetObjectWarped`로 알린 뒤 목표 Shot으로 Blend한다. 이 보정 없이 5m 등의 물리 깊이 이동을 일반 추적으로 처리하면 Blend 초반에 플레이어가 크게 확대되거나 프레임 밖으로 벗어날 수 있다. 실제 출력 Camera와 Viewport 위치도 검사했다.

Warp는 시각적 좌표계 보정이며 물리 Collider를 이동시키지 않는다. **2D가 활성인 동안** Side Anchor X=0과 Camera X=거리 규칙을 유지한다. 3D로 떠나는 비활성 Side Shot은 Blend 출발 구도를 보존하기 위한 깊이 offset을 잠시 가질 수 있다. 2D에 들어올 때는 Anchor를 X=0으로 복원하고 incoming camera의 PreviousStateIsValid를 초기화한다. 카메라 초기화와 동결은 Cinemachine의 상태/추적 API 범위에서 처리한다.

0.15초 쿨다운은 그대로다. 0.35초 Blend 중에도 기존 쿨다운과 접지 조건을 만족하면 반대 요청을 허용한다. 추가 차단 상태나 요청 큐를 두지 않고, 물리 성공이 새로 확정되면 Cinemachine의 중단 Blend로 현재 출력에서 다음 시점으로 연결한다. 반복 반대 요청과 최종 Main Camera 위치/회전, Lens 및 상태 일관성을 검증했다.

개발 씬의 Rigidbody는 Interpolate를 사용한다. Coordinator의 LateUpdate(-50)가 렌더링 Transform의 위치를 활성 추적점에 전달하고 Brain(실행 순서 100)이 LateUpdate에서 출력한다. 물리 단계와 접촉 확인은 기존 FixedUpdate 순서다. Main Camera를 이동 기준으로 읽지 않는다.

### 이동 기준과 수평 속도 정책

3D 이동은 기존 PlayerMotorMath의 수평 right/forward 계산과 대각선 제한을 재사용한다. Motor.MovementCamera만 Stable Movement Reference로 연결한다. 이 기준은 목표 3D yaw를 사용하며 Blend 중 Main Camera의 중간 회전을 따라가지 않는다. 자유 회전 입력이 있을 때만 의도된 yaw 변경을 반영한다. 2D는 기존 input.x→월드 ±Z이고 카메라 회전과 input.y를 무시한다.

| 3D→2D 후보 | 특성 및 판단 |
| --- | --- |
| A, 월드 Z만 유지 | 단순하지만 3D 카메라가 회전하면 화면 수평 이동의 대부분이 사라질 수 있음 |
| B, 기존 수평 속력과 진행 부호 유지 | 기존 진행을 기준으로 관성을 보존하며 새 입력 때문에 즉시 방향을 뒤집지 않음. 채택 |
| C, 새 입력 방향 우선 | 입력이 없으면 결정할 수 없고 반대 입력 순간에 관성을 강제로 뒤집을 수 있어 미채택 |

채택한 B의 부호는 **출발 3D 카메라의 수평 right와 기존 수평 속도의 내적**으로 정한다. 절댓값이 0.001m/s 이하면 화면 수평 진행이 모호하므로 Z 속도를 0으로 한다. 명확하면 기존 수평 속력의 크기를 기존 최대 속도 이내에서 유지해 ±Z로 옮긴다. 무입력 관성도 방향이 명확할 때만 이어지며 임의의 기본 부호를 사용하지 않는다.

예를 들어 yaw=-90도일 때 `(vx,vz)=(3,4)`는 +Z 속력 5가 된다. 같은 시점의 순수 X 속도는 화면 깊이 진행이므로 0이 된다. yaw=0도에서는 +X 진행이 화면 오른쪽이어서 +Z로 이어진다. 기준 카메라 방향 의존성은 의도한 화면 진행 연속성 정책이며, Pitch는 속력이나 부호에 영향을 주지 않는다.

2D→3D는 기존 부호 있는 Z 속도를 목표 3D의 수평 right로 옮긴다. 기존 +Z는 목표 화면 오른쪽, -Z는 왼쪽 관성으로 연결한다. 반대 입력이나 새 W/S 입력은 기존 Motor의 가속/감속으로 방향을 바꾸며 속도 변환이 새 입력을 우선하지 않는다. 최대 6m/s 및 기존 성능 수치를 유지하고 반복 변환에서 수평 속력을 증폭하지 않는다.

### 적용 시점과 복구

속도 정책은 선택적인 `IDimensionVelocityPolicy`로 연결했다. 물리 배치 직후 원래 수평 속도로 변환값을 계산해 보관하고, **실제 접촉을 확인한 TryCommit의 물리 경계에서 한 번 적용**한다. 특히 2D→3D의 새 X 속도를 접촉 시뮬레이션 전에 적용하면 기존 원본 깊이 검증을 벗어나므로, 접촉 확인 전에는 기존 Task 016 축 정책을 유지한다. Task 016-B의 ValidateCompletion 및 HasCurrentSupportContact는 수정하지 않았다.

커밋 때 Y는 그 순간의 실제 중력/접촉 해결 결과를 보존하고 각속도는 변경하지 않는다. 전환 전 Y를 다시 덮어써 물리 해결을 역행하지 않는다. 실패/취소 시 변환 예정값을 버리고 기존 Placement가 위치, 회전, 선속도, 각속도와 제약을 복구한다. 카메라가 없는 씬과 비활성 Coordinator는 기존 Task 016 축 정책을 사용한다.

Coordinator는 자신이 바꾼 Motor 참조, Camera Priority와 Brain DefaultBlend를 저장/복원한다. 재활성화 시 Controller의 현재 차원으로 다시 동기화한다. 런타임 Camera/추적 객체를 계속 생성하지 않으며 개발 씬에 명시한 세 Transform을 재사용한다. 물리 입력 수집과 점프 버퍼, Motor 일시 중단 및 GroundDetector 이벤트는 기존 경로를 유지한다.

### 개발 씬 조작

`Prototype_DimensionTransition`은 이제 원본 A의 3D 위치 `(-5,2.5,-2.25)`에서 시작해 착지한다. 기존 겹침 시험용 C에 초기부터 끼지 않도록 스폰 Z를 조정했다. 원본 A/B/C의 지형 배치와 Collider는 변경하지 않았다. Main Camera 하나에 Brain을 추가하고 두 CinemachineCamera와 Coordinator를 연결했다. `Prototype_Bootstrap`과 `Prototype_Projection2D`는 유지한다.

1. 씬을 열고 Play한다. 3D에서 마우스 또는 게임패드 오른쪽 스틱으로 시점을 회전한다.
2. WASD/방향키는 현재 목표 3D 카메라 기준 X/Z 이동이다. Space는 기존 점프다.
3. 착지 상태에서 E로 2D 전환한다. 물리 성공 후 약 0.35초 동안 정확한 측면 시점으로 이동한다.
4. 2D에서 A/왼쪽은 -Z, D/오른쪽은 +Z이다. 상하 이동 입력과 카메라 회전 입력은 무시한다.
5. 다시 E로 3D 복귀한다. 쿨다운 이후라면 Blend 중에도 반대 요청을 낼 수 있다. 공중 요청은 기존대로 거부한다.
6. A/B의 Z≈-1.5, B/C의 Z≈1.5 겹침에서 반복 전환해 대표 발판과 목표 접촉을 비교할 수 있다. 다른 원본 깊이로 가려면 그때의 2D 대표 발판이 선택되어야 한다.

3D 거리는 Coordinator Inspector, 2D Size와 양축 DeadZone/Damping은 Side Camera의 Lens/Position Composer Inspector에서 조절한다. 커서 잠금과 휠 줌 입력, 카메라 충돌/가림 회피, 낙하 선행 추적, UI/효과음 및 스테이지 제작은 이번 범위에 넣지 않았다. 카메라가 지형을 통과하거나 가려지는 극단적인 시점은 남아 있다.

### 기존 테스트 준비와 검증

개발 씬이 3D 시작이므로 기존 Scene/경계 fixture는 실제 물리 전환으로 2D 초기 조건을 만든다. 이 독립 물리 fixture에서는 Camera Coordinator/Brain을 비활성화해 기존 축 정책을 유지하고, 수동 PhysicsScene은 렌더 프레임이 없으므로 Interpolation=None으로 관측한다. 실제 Camera 통합 fixture는 기본 Interpolate와 카메라/속도 연결을 모두 켠 저장 씬으로 검증한다.

기존 요청/접촉/복구 기대값은 유지했다. 공중 거부의 ID 검사는 시작 ID=0 대신 준비 전환 후의 ID와 같아야 한다는 형태로 바꿔 여전히 **새 요청 ID가 발급되지 않음**을 검증한다. 실제 E키 정지 경계 준비는 입력 해제 지연과 감속 거리를 고려해 일찍 감속하며 B/C의 원본 선택 및 전환 후 대표 변경 검사는 그대로 유지한다. 초기 준비 실패 기록도 `Logs/Task017/BoundaryInitialResults.json`에 남겼다.

기존 진단과 목표 접촉 trace의 출력 경로만 `Logs/Task017/PhysicsRegressionTraces`, `TargetContactRegressionTraces`로 분리해 이전 Task 016-B 증거를 덮어쓰지 않는다. 신규 카메라 프레임은 `CameraTraces`에 저장한다. Runtime 로깅이나 검사 코드를 심지 않았다.

Task017 Category 관련 실행은 **44/44 통과**다. EditMode의 DimensionCameraMathTests 22개, 실제 Cinemachine/입력/시점/데드존/중단 Blend/실패 및 비활성화 PlayMode 11개, 실제 물리 속도 커밋/깊이 확인/복구 PlayMode 11개다. [FocusedResultsLatest.json](../Logs/Task017/FocusedResultsLatest.json)에 저장했다. 카메라와 새 속도 정책을 모두 켠 A/B 및 B/C 경계에서 대표 A/B로 변경되어도 목표 B/C 실제 접촉과 성공을 확인했다. 같은 활성 구성의 점프, 카메라 추적, 공중 E 거부 및 착지도 검증했다.

Warp와 Lens 보정 후 기본 A의 3D→2D Blend **147프레임**에서 피사체 중심 Viewport X/Y는 약 0.5를 유지했고, 관측한 프레임 간 피사체 높이 변화의 최댓값은 약 **1.24%**였다. 단순 Priority 확인으로 끝내지 않고 실제 Main Camera의 위치, 회전, Lens, Blend, 화면 안의 피사체 위치와 크기를 읽었다. [BlendMeasurement.json](../Logs/Task017/BlendMeasurement.json)과 `CameraTraces/`가 근거이며 모든 사용자 튜닝/프레임 조건에 일반화하지 않는다. 실행 중 Inspector에서 Blend=0.55초 및 거리 상한=10m를 지정했을 때 실제 다음 Blend의 Duration과 Composer 거리에 반영되는 것도 확인했다.

최종 전체 실행은 **709/709 통과**, 실패/건너뜀/불확정 0개, 82.60초다. 실행 ID `d85e737574714d3489086f05b39ec2ec`, [FullCompleteResults.json](../Logs/Task017/FullCompleteResults.json)에 전체 EditMode/PlayMode 결과를 보존했다. Task 016-B 저장 목록과 fullName을 대조해 **기존 665/665, 신규 44/44**, 기존 누락 0개를 확인했다. [RegressionComparison.json](../Logs/Task017/RegressionComparison.json)을 참고한다.

### 최종 감사와 지원 범위

별도 실제 PlayMode에서도 저장 씬의 3D 착지 → 2D 물리 성공/실제 Blend/정확한 측면 → 3D 물리 성공/실제 Blend/복귀를 확인했다. 조회 동안 559프레임이 진행했고 0.15초 쿨다운과 0.35초 Blend를 유지했다. 2D 완료 시 실제 Main Camera right≈+Z, up=+Y, X≈7, Orthographic=true였으며 3D 복귀 시 Perspective로 돌아왔다. [LiveVerification.json](../Logs/Task017/LiveVerification.json)은 자동화된 실행 중 상태 조회다. Keyboard/Mouse를 Input System에 전달한 PlayMode 테스트 및 CLI 조회를 **사람의 하드웨어 직접 플레이 검증으로 표현하지 않는다.**

| 생성/수정 | 파일과 범위 |
| --- | --- |
| 신규 Runtime | `Camera/DimensionCameraCoordinator.cs`, `Camera/DimensionCameraMath.cs`, `Dimension/DimensionTransitionVelocity.cs` |
| Runtime 수정 | `DimensionPhysicsTransition.cs`의 선택적 속도 정책/커밋 적용, `InputReader.cs`의 Look 수명, `PlayerMotor.cs`의 최대 속도 조회 및 Inspector 설명 |
| 참조 및 씬 | Runtime/PlayMode asmdef의 Unity.Cinemachine 참조, `Prototype_DimensionTransition.unity`의 3D 시작과 카메라 구성 |
| 신규 테스트 | `DimensionCameraMathTests`, `DimensionCameraSceneTests`, `DimensionVelocityTransitionTests` 및 meta |
| 기존 테스트 준비/출력 | `DimensionBoundaryTransitionDiagnosticsTests`, `DimensionPhysicsSceneTests`, `DimensionTargetContactTests` |
| 문서 | 이 문서와 PlayerMotor.md, 기존 이력 보존 |

`ValidateCompletion`과 `MatchesTarget` 블록을 시작 코드와 대조해 동일함을 확인했다. GroundDetector, SupportSurfaceSelector/Footprint, PositionCalculator/Placement, TransitionSession/Controller, ProjectionContactFilter, 중첩 예외 규칙, PlayerMotorMath와 원래 두 Prototype 씬은 시작 해시와 동일하다. 기존 이동/점프/유예/버퍼 수치도 모두 같고 Packages, 입력 자산 및 ProjectSettings 변경은 0개다. [ProtectedContractsAudit.json](../Logs/Task017/ProtectedContractsAudit.json), [MotorTuningAudit.json](../Logs/Task017/MotorTuningAudit.json), [ChangeAudit.json](../Logs/Task017/ChangeAudit.json)에 저장했다. 원본 프로젝트는 변경하지 않았다.

최종 Console은 **오류 0개, 경고 0개, compilationFailed=false**다. Console을 수동으로 비우지 않았다. 최종 Editor는 PlayMode 정지, sceneDirty=false, autoTick=false, runInBackground=false로 복원했고 스폰은 `(-5,2.5,-2.25)`이다. 출력 Camera/Brain/Coordinator 각 1개, CinemachineCamera 2개이며 활성 요청, 소유 중첩 예외 및 생성 ProjectionColliderLink 잔존은 0개다. [FinalResources.json](../Logs/Task017/FinalResources.json), [EditorFinal.json](../Logs/Task017/EditorFinal.json), [ConsoleFinalStatus.json](../Logs/Task017/ConsoleFinalStatus.json)을 참고한다.

소스/문서 공백 검사는 통과했고 Unity가 저장한 빈 `m_Name:` 필드의 뒤 공백만 씬 직렬화 형식으로 허용했다. 씬 YAML은 직접 편집하지 않고 Editor API로 작성/저장했다. [DiffChecks.json](../Logs/Task017/DiffChecks.json)이 근거다. 브랜치 `feature/dimension-controller`와 시작 HEAD `13b03029955fde03952a78052763fa210ec40d20`를 유지했고 Git 기록 변경은 수행하지 않았다. 복원용 시작 파일은 Git 제외 `Logs/Task017/Before/`에 있다.

현재 Unity/Windows 및 지원하는 정적 Box 범위에서 **Task 017 완료, Task 018 진행 가능**이다. 실제 빌드/다른 플랫폼, 장시간 및 모든 Domain/Scene Reload 조합, 사람의 직접 조작에 따른 시점 감각은 미검증이다. 지형 가림/카메라 충돌, 낙하 선행 추적, 커서 잠금/휠 줌, UI/효과음과 스테이지 제작은 미구현 범위다. Inspector의 극단적인 시점/튜닝과 복잡한 지형에서 구도를 보장하지 않는다. Logs는 로컬 증거이므로 공유할 때 별도로 보존해야 한다.

## Task 017-A — 실제 카메라 Blend 기반 요청 제한

### 기존 구조와 변경 정책

이 절이 현재 개발 씬의 정책이다. Task 017에서는 물리 트랜잭션 성공 시 Session이 `CurrentDimension`을 확정하고 그 시점부터 0.15초를 기다렸다. Coordinator는 이후 Update에서 Camera Priority를 바꾸고 Brain은 LateUpdate에서 기본 0.35초 Blend를 시작했다. 두 시간은 독립적이므로 기존 테스트는 Blend 도중 반대 요청으로 Blend를 중단하는 동작을 기대했다.

이제 `DimensionCameraCoordinator`가 `IDimensionTransitionRequestGate`로 읽기 전용 제한 상태를 제공한다. `DimensionController`가 기존 Session에 이를 연결하며 차원 소유권과 `Ready / Transitioning / Cooldown` 구조는 유지한다. 별도의 차원 상태 기계와 입력 대기열은 추가하지 않았다.

| 조건 | 기존 요청 제한 결과 |
| --- | --- |
| 물리 적용, 실제 접촉 확인 또는 롤백 진행 중 | `AlreadyTransitioning` |
| 성공 확정 후 Camera Priority가 아직 이전 차원인 구간 | `Cooldown` |
| Priority 변경 후 해당 Brain의 첫 갱신 전 | `Cooldown` |
| 실제 `brain.IsBlending == true` | `Cooldown` |
| Brain이 Blend 완료 또는 Cut을 평가한 직후 | 추가 고정 대기 없이 기존 접지/원본 조건 검사 |
| 실패/취소 후 복구 완료, 카메라 Blend 없음 | 추가 고정 대기 없음. 실제 접지 복구는 여전히 필요 |
| Coordinator, Brain, 출력 Camera 또는 목표 CinemachineCamera 비활성 | 카메라 Gate 해제. 물리 진행 및 접지 조건은 유지 |
| 목표 Camera의 Brain Channel 불일치 또는 Coordinator 제거 | 사용할 수 없는 카메라로 입력을 영구 차단하지 않음 |

Gate가 한 번 연결된 Controller는 Coordinator가 비활성화되거나 제거되어도 과거 0.15초 타이머를 다시 적용하지 않는다. 카메라 Gate를 전혀 연결하지 않은 독립 Controller/기존 수동 실행 주체는 이전 `CooldownSeconds` 계약을 유지한다. Inspector Tooltip에 이 구분을 표시했다. 개발 씬의 카메라 연결 환경에서는 `CooldownSeconds`를 10초로 설정해도 실제 Blend 종료 뒤 즉시 요청 가능하다.

### 실제 완료 감지와 수명

완료 여부의 기준은 Cinemachine의 `IsBlending`이다. 설정된 Blend 길이를 복사한 타이머나 `WaitForSeconds(blendSeconds)`는 사용하지 않는다. Inspector의 0초 Cut, 0.05초 및 0.55초 설정은 Brain의 실제 Duration/진행 상태로 검증한다. 진행 중 Inspector 값을 바꿔도 이미 생성된 Blend의 수명은 Cinemachine이 결정한다.

물리 성공은 FixedUpdate에서, Priority 변경은 Coordinator Update에서, Blend 선택은 Brain LateUpdate에서 일어난다. 그 사이의 공백은 목표 Camera와 `SelectedCamera`의 차이 및 `awaitingBrainUpdate` 한 개의 관측 플래그로 막는다. Priority를 설정한 뒤 **해당 Brain**의 `CinemachineCore.CameraUpdatedEvent`가 도착하면 플래그를 해제하고, 이후 실제 Blend 상태만 읽는다. 다른 Brain의 이벤트로 해제하지 않는다. 이 플래그는 차원이나 전환 결과를 소유하지 않는다.

OnDisable에서 이벤트 구독을 해제하고 대기 플래그를 정리한다. 비활성/제거된 Unity 객체와 비활성 출력 Camera, 목표 Camera 및 Channel을 조회해 사용 불가능한 카메라가 잠금을 유지하지 않도록 한다. 재활성화하면 기존 현재 차원에 대한 Camera 동기화와 실제 Brain 갱신을 다시 관측한다. Blend 강제 완료(`ActiveBlend = null`) 및 `ResetState()`는 root frame을 바꾸므로, 설치된 Cinemachine에서는 다음 Brain 평가 후 `IsBlending`에 반영된다. 그 전까지 실제 Blend가 남아 있는 동안은 제한을 유지한다.

`InputReader`는 변경하지 않았다. 기존 performed/canceled 및 `dimensionToggleHeld`가 누름 하나를 한 번만 전달한다. 물리 진행 또는 Blend 중 거부된 입력을 보관하거나 제한 해제 때 다시 제출하지 않는다. `TransitionState`, `CanToggle`, `EvaluateTransition`은 조회 순간의 카메라 상태를 읽으므로 Blend 종료 후 Controller Update를 한 번 더 기다릴 필요가 없다.

### Projection 시각적 불연속 진단

저장 씬에서 실제 Input System 및 물리 시뮬레이션을 실행하고 Brain이 출력 Camera 상태를 적용한 직후의 위치/회전, 투영 행렬, Viewport, Rigidbody와 렌더 Transform, Renderer enabled/active, 생성 Projection의 Collider/Renderer를 기록했다. 테스트는 3D 카메라 yaw를 기본 -90도에서 -72도로 회전한 뒤 원본 A에서 왕복한다. 사람의 하드웨어 직접 플레이나 픽셀/가림 판정은 아니며, 화면상 위치와 크기는 `WorldToViewportPoint`로 계산한 투영값이다.

| 구분 | 확인한 사실과 해석 |
| --- | --- |
| 플레이어 깊이 순간 이동 | 물리 적용 단계에서 Rigidbody와 렌더 Transform X가 -5→0으로 바뀌지만 차원은 아직 3D, 카메라는 이전 추적 위치다. 성공 확정 전 Brain 프레임에서도 이 조합을 확인했다. 반대 방향은 0→-5이며 기존 Orthographic 시점에서는 화면 중심 변화가 작다 |
| 성공 확정 시 기존 Warp | Coordinator가 성공한 차원을 보고 기존 outgoing shot에 X 이동을 반영한다. Camera 위치의 약 5m 이동은 연속적인 Pose Blend와 별개의 기존 처리이며 고정된 배경의 상대 구도에는 영향을 줄 수 있다 |
| 원본/투영 지형 표현 | 원본 A/B/C Renderer의 위치와 enabled/active는 유지된다. 생성된 Projection 3개에는 Renderer가 없고 BoxCollider 및 매핑만 있다. 지형 Renderer를 3D에서 2D 표현으로 켜고 끄는 동작은 관측되지 않았다 |
| Perspective/Orthographic | Blend weight 약 0.5에서 `orthographic` 및 투영 행렬의 m32/m33이 (-1,0)↔(0,1)로 바뀐다. 플레이어 깊이에 맞춘 기존 Lens 보정이 서로 다른 깊이의 모든 지형까지 연속으로 만들지는 못한다. 원본 지형의 투영 위치와 크기 변화는 실제 수치로 확인했다 |
| 카메라 위치/회전 Blend | 렌즈 모드 변경 전후에도 카메라 Pose는 작은 단계로 이동/회전했다. 따라서 해당 프레임의 지형 크기 변화를 Pose Blend 중단으로 설명할 근거는 없다. 성공 확정 시 Warp의 별도 이동은 위 항목과 구분한다 |
| Renderer 표시 상태 | 기록 전체에서 enabled/active 변경 0회. 가림, 잘림 및 사람이 느끼는 어색함의 정도는 별도의 렌더/직접 플레이 검증이 필요하다 |

원시 기록은 `Logs/Task017A/CameraTraces/ProjectionTraceSeparatesPhysicsPoseLensAndRendererChanges.json`, 요약은 [ProjectionMeasurement.json](../Logs/Task017A/ProjectionMeasurement.json)이다. `MeasureProjection.ps1`로 다시 계산할 수 있다. 위 원인의 상태/투영 변화는 측정했지만, 모든 시점/깊이/프레임 조건의 시각적 품질로 일반화하지 않는다.

### 후속 연출 개선안 비교 — 이번에는 구현하지 않음

| 방향 | 기대 효과 | 남는 문제 및 비용 |
| --- | --- | --- |
| 최소 변경: 기존 outgoing shot의 깊이 보정을 물리 적용 시점과 동기화하고 롤백 때 카메라/추적 Transform도 복원 | 미확정 물리 단계에서 플레이어만 먼저 화면 밖으로 이동하는 구간 완화 | 성공 전에 표시 상태도 임시 변경되므로 취소 복원이 필요. 고정 배경의 깊이 변화와 렌즈 모드 불연속은 남음 |
| 플레이어 표시를 물리 본체와 분리해 성공 확정까지 이전 표시 위치 유지 | 물리 접촉 검증/롤백을 그대로 두고 임시 깊이 이동 노출 방지 | 렌더 proxy와 표시 트랜잭션이 필요하며 지형의 투영 모드 변화는 별도 처리 필요 |
| 별도 연출: 짧은 화면 전환 효과 또는 두 투영의 RenderTexture 합성 | 깊이 이동, 배경 구도 및 투영 모드 변경을 함께 감추거나 의도적인 차원 연출로 표현 | UI/합성, 추가 렌더 비용과 수명/취소 설계 필요. 단순히 Blend 시간을 늘리는 것만으로 투영 모드 불연속은 제거되지 않음 |

우선 미확정 깊이 이동을 카메라 표시와 동기화하는 작은 후속 작업을 권장한다. 투영 모드 변경까지 부드럽게 만들려면 별도의 표시/합성 연출 작업으로 분리한다. 어느 안도 PlayerMotor 수치, GroundDetector 기준, 원본 깊이/위치 정렬이나 Projection 충돌/매핑 규칙을 바꿀 필요는 없다. 이번 작업은 기존 Warp, Lens 보정, Renderer, 씬 자산 및 카메라 시각 연출을 변경하지 않았다.

### 변경 파일과 검증 범위

| 파일 | 변경 |
| --- | --- |
| `Scripts/Dimension/DimensionTransition.cs` | 읽기 전용 요청 Gate 계약 추가 |
| `Scripts/Dimension/DimensionController.cs` | 카메라 Gate 연결 및 비활성/제거 객체 조회 |
| `Scripts/Dimension/DimensionTransitionSession.cs` | 기존 Cooldown 구조에서 카메라 Gate로 타이머 대체, 독립 실행 계약 유지 |
| `Scripts/Camera/DimensionCameraCoordinator.cs` | 실제 Blend 및 첫 Brain 갱신 관측, 수명 정리 |
| `Tests/EditMode/DimensionControllerTests.cs` | 타이머 대체, 즉시 해제, Cut/실패/취소 검증 추가 |
| `Tests/PlayMode/DimensionCameraSceneTests.cs` | 실제 E 입력/Blend/중단/비활성/재초기화/Projection 진단 추가 |
| `Tests/PlayMode/DimensionPhysicsSceneTests.cs` | 비활성 카메라 환경의 즉시 재요청 정책 및 held 입력 검증 |
| `Tests/PlayMode/DimensionBoundaryTransitionDiagnosticsTests.cs`, `DimensionTargetContactTests.cs` | 기존 검증은 유지하고 이번 trace 출력 경로로 분리 |
| `Docs/DimensionController.md` | 현행 정책, 진단 근거와 후속 개선안 기록 |

위 Scripts/Tests 경로는 `Assets/_DimensionTraveler/` 기준이다. 기존 `OppositeRequestsInterruptBlendAfterTheUnchangedCooldown`은 새 요구사항과 반대이므로 `OppositeRequestsStayBlockedUntilEachRealBlendEnds`로 바꾸고 실제 Blend 전 구간 거부와 종료 직후 허용을 확인한다. 저장 씬에서 카메라를 끈 기존 입력 테스트도 과거 0.03초 대기 대신 즉시 재요청을 기대한다. 다른 물리/위치/접촉 기대값은 유지했다. 실패/취소 재시도는 고정 시간 대신 실제 접지 후보 복구를 기다린다. 기존 테스트를 삭제하거나 건너뛰지 않았다.

설치된 `CinemachineBrain.md`, Brain/BlendManager/LensSettings 소스와 Pipeline의 `scripts.md`, `build-and-compilation.md`, `editor-lifecycle-and-observability.md`, `runtime.md`를 기준으로 실행/관측했다. 테스트 결과, Console, 변경 파일 및 보호 대상 해시는 `Logs/Task017A/`에 보관한다. Git 명령은 실행하지 않는다.

### 최종 결과

전체 EditMode/PlayMode 실행은 **728/728 통과**, 실패/건너뜀/불확정 0개, 104.86초다. 실행 ID는 `3ff3450053b745b79392ed0ef8b3cc18`이며 [FullResults.json](../Logs/Task017A/FullResults.json)에 저장했다. 이전 709개 fullName 목록과 위 한 건의 이름 변경을 대조해 **기존 709/709, 신규 19/19**, 누락 0개를 확인했다. 신규는 Session EditMode 4개, 실제 씬 PlayMode 15개다. 경계 진단 34개와 목표 접촉 28개도 전부 통과했다. [RegressionComparison.json](../Logs/Task017A/RegressionComparison.json)을 참고한다.

양방향 실제 E 입력 거부, 첫 Brain 평가 이전의 두 공백, Blend=0/0.05/0.55초, 종료 직후 재요청, 물리 진행/Blend 중 누른 키 유지, 실패/취소 복구, Coordinator/Brain/목표/출력 Camera 비활성, 강제 Blend 완료, Brain Reset/재활성화 및 Coordinator 제거를 검증했다. 최초 집중 실행의 중단/Reset 검증 두 건은 Brain setter를 호출한 즉시 live blend가 바뀐다고 가정해 실패했으며, 설치 소스와 관측에 따라 **실제 다음 Brain 평가**를 확인하도록 수정했다. 최초 전체 실행의 실패 두 건은 비활성 카메라의 과거 타이머 기대 및 복구 후 접촉 재수집 시점이었다. 초기 실패 결과도 `FocusedResults1.json`, `FullResults1.json`에 보존했다. Runtime 접지 판정이나 실패를 성공으로 바꾸지 않았다.

최종 Projection 진단은 Brain 출력 적용 직후 **261프레임**, 전체 관측 512개다. 3D→2D 미확정 깊이 이동 때 플레이어 중심 Viewport는 약 (0.50,0.50)→(0.837,-0.070), 높이는 약 131% 증가했다. 성공 확정 전의 실제 렌더 Transform을 기준으로 계산한 값이다. 렌즈 모드 전환은 각각 Blend 약 0.176/0.175초, weight 약 0.506/0.501에서 관측했다. 두 모드 변경 프레임의 플레이어 높이 변화는 약 2.41%/2.47%이며, 지형의 서로 다른 깊이는 더 큰 크기/위치 변화를 보였다. 예를 들어 3D→2D에서 원본 B 높이는 Viewport 약 0.320→0.135다. 모드 변경 전후 Pose 이동은 약 0.036/0.039m, 회전 약 0.30/0.33도로 작았고, 성공 확정 Warp의 약 5m 이동과는 별개다. Renderer 표시 상태 변경은 0회다. 이 수치는 해당 yaw/원본/프레임 조건의 관측이며 일반적인 시각 품질 기준이나 픽셀 기반 가림 판정이 아니다.

자동 테스트 밖에서도 저장 씬을 PlayMode로 실행해 **205프레임 진행**, 3D 착지→2D 실제 Blend→3D 실제 Blend→복귀, 두 Blend 중 거부 및 종료 직후 Gate 해제를 조회했다. [LiveVerification.json](../Logs/Task017A/LiveVerification.json)에 저장했다. 실제 하드웨어를 사람이 조작한 검증은 수행하지 않았다.

시작 파일 해시와 비교해 보호 대상 89개 변경 0개다. Motor/접지/Support 선택/PhysicsTransition/위치 배치/Projection/입력/씬/Packages/ProjectSettings는 유지했다. 카메라의 기존 UpdateOrientation, ApplyLook, RefreshActiveTarget, LateUpdate, ReinterpretVelocity 및 Update 본문은 동일하고, SynchronizeCamera에는 표시 변경 없이 Brain 관측 플래그만 추가했다. 변경은 Runtime 4개, 테스트 5개, 문서 1개이며 뒤 공백 검사 0건이다. [ChangeAudit.json](../Logs/Task017A/ChangeAudit.json)을 참고한다. 변경 전 기록과 복원용 파일은 `Logs/Task017A/Before/` 및 `BeforeManifest.json`에 보관했다.

최종 Unity Console은 **오류 0개, 경고 0개, compilationFailed=false**이며 Console을 비우지 않았다. [ConsoleFinalStatus.json](../Logs/Task017A/ConsoleFinalStatus.json), [ConsoleSinceStart.json](../Logs/Task017A/ConsoleSinceStart.json)에 저장했다. 최종 Editor는 PlayMode 정지, sceneDirty=false, autoTick=false, runInBackground=false로 시작 상태에 복원했다. 출력 Camera/Brain/Coordinator 각 1개, 활성 요청/소유 예외/생성 Projection 잔존은 0개다. [FinalResources.json](../Logs/Task017A/FinalResources.json), [EditorFinal.json](../Logs/Task017A/EditorFinal.json)을 참고한다. Git 명령 및 브랜치 변경/커밋/Push/병합은 수행하지 않았다.

검증한 Unity/Windows 및 현재 정적 Box 개발 씬 범위에서 **Task 017-A 완료, Task 018 진행 가능**이다. 확인한 시각 불연속은 이번에 변경하지 않았으며 위 별도 연출 개선 과제로 남긴다. 다른 플랫폼/빌드, 모든 Reload 조합, 임의의 카메라 스케줄러와 장시간 실행 및 사람의 시각 품질 평가는 검증 범위 밖이다.

## Task 018 — Dimension Controller 최종 통합 검증

### 결과와 변경 범위

기존 기능의 최종 검증 작업이다. **전체 728/728 통과**, 신규 테스트 0개, 삭제/건너뜀/기대값 변경 0개다. Runtime, 테스트, 씬, 입력 자산과 튜닝은 변경하지 않았다. 변경한 기술 문서는 이 파일 하나이며 이전 이력을 유지한다. 별도 자동 입력 검증에서도 새 게임플레이 결함을 재현하지 않아 Runtime 수정과 재현 테스트를 추가하지 않았다.

시작 시 Task 017-A 검증 당시의 파일 해시와 현재 **224개 파일이 모두 같음**을 확인했다. [SourceContinuityAudit.json](../Logs/Task018/SourceContinuityAudit.json)에 근거를 남겼다. 네 문서 PlayerMotor/GroundDetector/WorldProjection/DimensionController와 실제 소스를 대조하고, 이미 검증한 개별 설정과 수학/접촉 사례는 기존 결과를 재사용했다. 우선 기존 활성 카메라 경계 통합 테스트 1개를 실행한 뒤, 부족한 반복 수명과 실제 조작 흐름만 자동 입력으로 확인했다. 최종 전체 EditMode/PlayMode 실행은 **1회**다.

### 시스템 전체 구성과 상태 소유권

| 구성 | 소유 상태와 책임 |
| --- | --- |
| DimensionController / 내부 DimensionTransitionSession | 현재 차원의 유일한 소유자. 요청 ID, 승인/거부, Transitioning/Cooldown 및 성공/실패/취소 결과 관리 |
| InputReader | 독립 복제 액션의 이동/Look/점프 입력과 E 누름 경계 수집. 거부된 E를 저장하거나 재실행하지 않음 |
| GroundDetector / SupportSurface | 실제 접촉, 현재 대표 지지와 원본 메타데이터 관측. 코요테 기회나 Probe를 실제 접지로 사용하지 않음 |
| DimensionPositionCalculator / Placement | 현재 매핑과 명시 깊이, 목표 지지/중첩 계획 계산. Rigidbody 깊이 배치와 스냅샷 복원 |
| DimensionPhysicsTransition | 물리 전환 실행, Collider 필터/접촉 보정 등록/이동 모드 변경과 실제 목표 접촉 검증. 성공 커밋 전 논리 차원은 변경하지 않음 |
| DimensionOverlapExceptions | 실제 침투 Collider 쌍만 임시 무시. 요청별 소유권과 완전 이탈/복구 관리 |
| WorldProjectionGenerator / ProjectionContactFilter | 원본별 투영 Box와 현재 매핑, 등록된 플레이어의 확정된 내부 상단 경계 법선 보정. 차원 상태를 소유하지 않음 |
| PlayerMotor / DimensionTransitionVelocity | 기존 이동/점프와 물리 Y 속도 보존. 목표 기준의 수평 속도 변환을 물리 성공 커밋에서 한 번 적용 |
| DimensionCameraCoordinator / Cinemachine Brain | 확정된 차원의 카메라/안정된 이동 기준 연동, 실제 Blend 관측 Gate 제공. 별도의 차원 상태 기계 없음 |

표현은 나뉘어 있어도 상태 소유권을 복제하지 않는다. **Transitioning 동안의 임시 물리 모드와 아직 확정되지 않은 논리 차원은 의도된 트랜잭션 단계**다. 이 구간을 정상 완료 상태로 평가하지 않는다. 커밋 이후에는 논리 차원, 물리 필터와 X 제약, Motor, GroundGeometry 및 목표 카메라가 일치해야 한다. 출력 카메라의 위치/회전과 투영 방식은 실제 Blend가 끝나야 최종 시점에 도달한다.

### 입력부터 물리와 카메라 완료까지의 순서

1. Input System의 E performed가 `dimensionToggleHeld`를 통해 누름당 한 번 Controller에 전달된다. canceled에서 다음 누름을 허용한다.
2. Controller가 활성/진행/Gate/목표, 실제 접지, 유효 원본과 명시 깊이, 실행 주체를 검사한다. 거부 시 새 요청 ID를 발급하지 않는다. 승인 시 원본을 캡처하고 Transitioning으로 들어간다.
3. 물리 단계에서 실행 주체가 현재 원본/투영 매핑과 형상을 재검증하고 목표 위치와 실제 지지 가능한 계획 Collider 집합을 계산한다. 2D는 X=0, 3D는 선택한 원본의 명시 깊이이며 Y/Z는 보존한다.
4. 이동을 잠시 중단하고 복구 스냅샷과 요청 소유 예외를 준비한다. 선택한 정상 지지를 예외로 만들지 않으며 목표 모드에서 충돌할 실제 침투 쌍만 등록한다.
5. Rigidbody 위치 배치 후 플레이어별 충돌 필터와 X 제약, Motor 모드, GroundGeometry 및 투영 접촉 보정 등록을 전환한다. 기존 접촉 후보는 초기화하고 다음 실제 물리 시뮬레이션을 기다린다.
6. PhysX와 기존 ProjectionContactFilter가 접촉을 처리하고 GroundDetector가 실제 접촉 묶음을 갱신한다. 법선 0.65, 상승 속도 0.1, 13개 샘플, 15%포인트 히스테리시스를 유지한다.
7. 이후 물리 단계에서 실행 ID/원본/매핑/깊이/필터/모드/제약 및 계획한 목표 집합의 실제 지지 접촉을 확인한다. 대표 SupportSurface가 바뀌어도 계획한 목표 실제 접촉이 유효하면 허용한다. 무관한 동일 Identity 접촉이나 샘플 점수만으로 성공시키지 않는다.
8. 성공 커밋에서 현재 물리 Y를 유지한 수평 속도를 적용하고 이동을 재개한다. Session만 CurrentDimension을 확정한다. 실패/취소는 복구가 끝난 뒤 실행을 종료한다.
9. Coordinator Update에서 확정된 차원의 Priority와 기존 Warp/Lens/추적 구성을 반영한다. Brain의 첫 평가 전까지 Gate를 유지하고 해당 CameraUpdatedEvent 이후 실제 IsBlending을 관측한다.
10. Brain LateUpdate의 실제 Blend가 끝나면 추가 고정 대기 없이 다음 **새 E 누름**을 검사한다. 카메라 Gate가 연결된 환경에는 0.15초를 더하지 않는다. Gate를 전혀 연결하지 않은 독립 Controller의 기존 타이머 계약은 유지한다.

### 성공, 정상 거부와 실패 및 복구

성공은 요청 ID와 캡처한 원본/현재 매핑의 유효성, 목표 깊이 오차 0.0001m 이하, 물리 필터/이동/접지 모드와 제약 일치, 실제 접지 및 계획한 목표 집합의 적어도 한 유효 접촉을 모두 요구한다. Task 016-B의 `ValidateCompletion`과 `MatchesTarget`, Task 017-A의 요청 Gate는 변경하지 않았다.

공중/코요테, 진행 중, Blend 중 또는 무효 지지에 대한 **요청 전 거부**는 실행 중 롤백과 다르다. 전자는 기존 차원과 승인 ID를 유지한다. 승인이 난 뒤 위치 계산/목표 접촉/필터/원본 등이 무효화되거나 취소되면 위치/회전, 선속도/각속도, 제약, 필터, Motor 모드, GroundGeometry/생성기, 이번 요청의 새 예외와 접촉 보정 등록을 복원한다. 오래된 완료 통지는 현재 실행을 커밋하거나 쿨다운을 연장하지 않는다.

복구는 과거 접촉을 복제하지 않으므로 Ready 이후에도 실제 접촉이 재수집되기 전에는 새 요청이 NotGrounded일 수 있다. 이는 복구 실패나 카메라 잠금과 구분한다. 외부에서 Rigidbody를 kinematic으로 바꿔 복구할 수 없는 경우에는 복구가 가능해질 때까지 Transitioning/이동 중단을 유지하는 기존 계약이다. Ready나 성공으로 가장하지 않는다.

### 충돌 분리와 쌍별 예외

생성된 투영 Collider 자체를 매 전환마다 파괴하거나 전체 지형 충돌을 끄지 않는다. 플레이어별 필터로 3D 원본과 2D 투영의 충돌을 분리하고 생성기의 충돌 lease와 접촉 보정 등록 수명을 관리한다. RuntimePriority=63 및 이 Unity 버전의 64 경계값 처리도 유지한다.

일시 예외는 Player Collider와 침투 Terrain Collider의 쌍만 소유한다. 목표 지지를 보호하고, 이전부터 외부에서 IgnoreCollision=true였던 쌍은 빌린 상태로 처리한다. 새 요청 취소 때는 그 요청의 새 소유 쌍만 해제하며 이전 성공의 소유권을 잃지 않는다. 실제 완전 이탈은 타이머가 아닌 native pose의 침투 검사로 확인하고 소유한 ignore를 복원한다.

이번 자동 입력에서도 기존 씬의 Overlap C 안에서 A로 복귀해 소유 예외와 native IgnoreCollision=true, 실제 정상 지지의 IgnoreCollision=false를 확인했다. Z 방향 완전 이탈 뒤 소유 쌍 0개와 native ignore=false를 확인했다. 기존 실패/취소/외부 ignore/여러 겹침/비활성화 복구 사례는 기존 테스트와 최종 전체 실행으로 확인했다.

### 실제 검증한 시나리오와 재사용 범위

| 구분 | 이번 실제 실행 및 재사용한 기존 검증 |
| --- | --- |
| A 기본 흐름 | 저장 씬 3D 착지, 실제 마우스 Look, E로 2D와 X=0, 이동/점프/착지, B 선택 뒤 X=5 복귀, 목표 카메라 기준 3D 이동 재개를 자동 입력으로 확인 |
| B 경계 | 기존 `ActiveCameraAndVelocityPolicyPreserveBothBoundaryTransitions` 1개 우선 실행: 1/1, 5.83초. 전체 실행에서 경계 진단 34개와 목표 접촉 28개도 재검증. 정지/이동/반대 입력, 대표 변경과 계획 목표 실제 접촉 규칙 유지 |
| C 점프/접지 | 실제 저장 씬의 점프 중 E 거부와 착지, 3D 실제 바깥 끝 낙하 및 코요테 기회가 남은 E 거부 확인. 가변 점프/버퍼/유예/접지 선택은 기존 JumpAssist/JumpInput/GroundSupport/PlayerJump/GroundDetector 테스트 재사용 및 전체 실행 |
| D 카메라/입력 | 자동 입력의 Look, Blend 중 이동 기준과 E 유지, 매 전환 후 모드/카메라 일치, Coordinator/InputReader 재활성화 확인. 데드존, 양방향 Gate, 짧은/긴 Blend 및 중단/Reset/비활성화는 기존 CameraScene/CameraMath 테스트 재사용 및 전체 실행 |
| E 충돌/복구 | 실제 Overlap C 진입과 이탈/정상 지지 보호 확인. 실패/취소의 위치/속도/필터/모드 복원, 중복 및 오래된 통지는 기존 PhysicsTransition/Rules/Controller/Position/Velocity 테스트 재사용 및 전체 실행 |

정상 무입력 감속, 반대 입력의 감속 후 방향 반전, 실제 접촉 이후 한 번의 속도 재해석과 물리 Y/각속도 보존은 기존 Math/Velocity/CameraScene 테스트에 맡겼다. 설정 조합별 테스트를 늘리지 않았다. 최종 결과별 fullName과 시나리오 연결은 [CoverageMap.json](../Logs/Task018/CoverageMap.json)을 참고한다.

### 반복 안정성 및 자동 입력 결과

Unity Test 개수를 추가하는 대신 `Logs/Task018/VerifyIntegration.cs`를 Assets 밖에서 일회성 실행했다. 가상 Keyboard/Mouse를 실제 Input System에 전달하고 Unity 자동 FixedUpdate/PhysX/Brain 루프를 사용했다. Rigidbody나 지형을 직접 옮겨 전환을 성공시키지 않았다. 마지막 충돌 이탈 경로의 yaw 정렬에는 기존 ApplyLook API를 사용했고, 입력/비활성화 조작은 PlayMode 안의 임시 상태다.

- 전체 **4080프레임**, 승인 전환 **16회 성공**, 예상하지 못한 롤백 0회다. 기본 경로와 Overlap C 경로 외에 B에서 **정지 왕복 6회**를 확인했다.
- 성공 커밋의 목표 X 오차와 정지 왕복의 원본 깊이/Y/Z 최대 오차는 모두 **측정값 0m**다. 검사 허용치는 기존 깊이 규약과 같은 0.0001m다. 장시간/모든 위치에서 영 오차를 보장한다는 뜻은 아니다.
- 각 커밋에서 실제 계획 목표 지지 접촉을 확인했고, 정지 왕복의 원본 ID는 B, 명시 깊이는 5였다. 각 정지 왕복 후 소유 예외는 0개였다.
- Coordinator와 InputReader를 두 번 비활성/재활성화해도 Controller 입력 구독과 Coordinator Brain 구독은 각각 **1→1**, 동일 이벤트의 중복 target은 0개였다. 3D의 GroundDetector ContactEvent는 **1→1**, 원본 모드의 ContactModify/CCD 등록은 **0→0**이었다.
- 매 전환 후 Motor/접지 모드와 X 제약, 논리 차원 및 카메라를 확인했다. E를 Blend 종료 이후에도 유지한 구간에서 승인 ID가 늘지 않았고 다음 새 누름은 정상 처리됐다. 영구 입력 잠금은 관측하지 않았다.
- 실제 발판 끝 이탈 후 약 **5.52ms**에서 코요테 점프 기회=true, 실제 접지=false인 상태의 E가 NotGrounded로 거부됐다. 이후 Y≈0.466m까지 정상 낙하하고 현재 지지가 비어 있었다. 점프 중 거부와 함께 이 실행의 정상 공중 거부는 2회다.

최초 계측에서 자유 3D 이동 뒤 X≈5.00995를 그대로 왕복 기준으로 삼아 약 9.95mm 차이를 기록했다. 실제 샘플과 `TryCalculateTargetPosition`을 대조하면 **원본의 명시 깊이 X=5로 복귀하는 정상 동작**이다. 누적 오차의 기준만 명시 깊이와 기존 Y/Z로 바로잡았으며 허용치를 늘리거나 Runtime/기존 테스트 기대값을 바꾸지 않았다. 최초 결과 [LiveIntegrationAttempt1.json](../Logs/Task018/LiveIntegrationAttempt1.json)도 보관했다. 최종 [LiveIntegration.json](../Logs/Task018/LiveIntegration.json)이 자동 입력의 상세 근거다.

### 시각적 불연속과 물리/조작 영향 구분

Task 017-A의 정지 조건 기록과 원시 trace는 재사용했다. 이번에는 3D Look 후 D를 누르며 A에서 2D로 들어가는 동안 **228개 Brain 출력 프레임**을 추가 관측했다. 실제 사람의 플레이, 픽셀/가림 평가 또는 체감 품질 평가가 아니다. 화면 위치/크기는 렌더 Transform의 WorldToViewportPoint 측정이다.

| 항목 | 이번 관측과 판정 |
| --- | --- |
| 카메라 위치 | 성공 확정 시 기존 Warp로 최대 프레임 이동 약 **4.975m**. 위치 불연속은 실제 존재하며 고정 배경 구도에 영향을 줄 수 있음 |
| 카메라 회전 | 이번 관측의 최대 프레임 회전 약 **0.446도**. Lens 모드 변경 프레임은 약 0.357도. 이 조건에서 별도의 급격한 회전 점프를 뒷받침하는 수치는 없음 |
| 플레이어 화면 크기/중심 | 성공 확정 전 물리 X 이동에서 중심이 약 (0.505,0.500)→(0.846,-0.058), 높이가 약 **129.2% 증가**. 이전 정지 조건 약 131%와 같은 종류의 노출이며 재현 조건에 따라 수치가 다름. 화면 중심 이탈과 시인성 저하 가능성은 남음 |
| 원근 투영 | 실제 Blend 약 0.177초에서 Perspective→Orthographic, 행렬 m32/m33이 (-1,0)→(0,1). 이번 이동 조건의 해당 프레임 피사체 높이 변화는 약 0.49%였으나 지형 깊이/시점마다 다르며 과거 정지 조건의 약 2.4% 기록과 구분 |
| 이동 기준 | 새 Look 없이 Blend가 진행되는 구간의 기준 yaw 차이 **0도**, Motor 참조 불일치 **0프레임**. 미확정 깊이 이동 시에도 D 입력에 대해 실제 Z 속도 약 +2.763m/s, X 속도 0으로 2D 이동을 유지. 전체 16회에서 깊이/모드 실패나 예상하지 못한 롤백 없음 |

불연속은 다시 측정했지만 **관측 조건에서 물리 전환 실패나 이동 기준 전환 오류로 이어지는 새 결함은 재현하지 못했다.** 화면 밖 중심을 보며 사람이 방향/속도를 판단하는 데 미치는 영향까지 정상이라고 확정하지 않는다. 이는 아래 직접 플레이의 반응성/시인성 항목으로 남긴다. 이동 기준은 출력 Camera Transform과 분리된 목표 reference라는 기존 설계를 유지한다. 실제 Look 입력으로 의도적으로 yaw를 바꾸는 경우까지 방향이 고정된다는 주장은 아니다.

원본 A/B/C Renderer 위치/표시 상태 유지 및 투영 Collider에 Renderer가 없다는 Task 017-A 진단도 그대로다. 이번 작업은 카메라 Warp, Lens, Renderer, 후처리나 디졸브를 변경하지 않았다. [VisualImpact.json](../Logs/Task018/VisualImpact.json)에 현재 이동 조건의 측정과 원시 프레임 연결을 남겼다.

### 사람이 직접 확인할 절차 — 아직 미실행

아래 항목은 자동화 통과로 대체하지 않는다. `Prototype_DimensionTransition`을 열고 Play하며, Inspector의 Rigidbody 위치와 실제 Game 뷰를 함께 관찰한다. 게임 시간이 정상 진행하고 Game 뷰가 입력을 받고 있는지 먼저 확인한다.

1. 시작 위치 (-5,2.5,-2.25)에서 A 착지를 기다린다. WASD/방향키와 마우스 Look으로 지상 이동, 가감속, 시점 회전 및 3D 방향의 직관성을 확인한다.
2. 착지한 상태에서 E를 한 번 누른다. X=0, 정확한 측면 Orthographic 시점과 2D A/D의 -Z/+Z 이동을 확인한다. 작은 좌우 이동과 점프에서 수평/수직 데드존과 추적 반응을 체감한다.
3. Space를 짧게/길게 눌러 점프 차이를 비교하고 공중 E가 거부되는지 본다. 착지 직전 짧은 Space 탭은 버퍼 점프를 한 번만 만들고, 착지 후 새 E는 허용되어야 한다.
4. 2D에서 B 중심(Z≈0)으로 이동해 정지한 뒤 E로 3D 복귀한다. X≈5와 3D 카메라 기준 이동 재개를 확인한다. 2D에서 C가 선택되는 위치(Z≈3)에서도 3D 복귀 X≈-10을 확인할 수 있다.
5. A/B(Z≈-1.5)와 B/C(Z≈1.5)에서 양방향으로 걷고 정지/반대 입력을 섞어 E를 누른다. 순간적인 목표 차원 후 되돌아오는 불필요한 롤백, 경계 들뜸 또는 접지 상실이 없어야 한다. 경계의 대표 지지가 바뀌는 것 자체는 실패가 아니다.
6. 실제 Blend 중 E를 여러 번 누르거나 길게 유지한다. Blend 중 추가 전환이 없고, 완료 뒤에도 유지한 E가 자동 실행되지 않으며 놓았다 새로 누르면 즉시 전환되어야 한다.
7. 3D 시점을 회전한 뒤 이동하며 전환한다. D/A 관성이 새 입력 때문에 즉시 뒤집히는지, 무입력 감속과 반대 입력이 직관적인지, Blend 중 조작 방향이 출력 카메라 회전에 끌려가는지 체감한다.
8. 특히 A에서 회전한 3D 시점으로 2D 진입할 때 플레이어 중심 이탈/크기 변화, 약 5m Warp와 배경 이동, 중간 투영 모드 변화를 살핀다. 조작을 놓치거나 목표 발판 판단이 어려운 조건은 yaw, 위치, 입력 방향과 함께 기록한다. 단순 자연스러움과 조작 실패를 구분한다.
9. 2D의 A에서 Z≈-3.5로 이동한 뒤 3D로 복귀해 기존 Overlap C 내부에서 빠져나온다. 완전 이탈 후 다시 접근하면 정상 벽 충돌이 복구되어야 한다. 정상 지지 발판을 통과하거나 지형 전체 충돌이 사라지면 안 된다.
10. 3D A에서 +Z 방향 실제 바깥 끝으로 이동해 정상 낙하를 확인한다. 접지가 사라진 직후 E는 거부되어야 한다. 짧은 코요테 점프 기회가 남는 것과 실제 접지를 구분한다. 종료 후 Play를 멈추고 Runtime 상태를 씬 자산으로 저장하지 않는다.

직접 확인할 최종 항목은 **이동 조작감, 전환 반응성, Blend 자연스러움, 원근감, 속도 재해석의 직관성, 경계 시인성과 전환 안정성**이다. 관측한 조건/기대/실제 결과를 남겨야 하며 이 문서는 사람이 수행했다고 주장하지 않는다.

### 지원 범위와 남은 과제

- 현재 Unity 6000.7.0f1 Windows와 저장된 개발 씬, 지원하는 정적 Box/플레이어 형상 및 명시적 원본/매핑 범위에서 확인했다. 일반 Mesh, 이동 발판 속도 전달, 임의 런타임 컴포넌트 교체와 복잡한 동적 지형을 확장 지원하지 않는다.
- 외부가 소유 기간에 같은 IgnoreCollision bool을 다시 쓰는 경우 소유자 변경을 구분할 수 없다. 삭제된 외부 지형을 복구하거나 물리 시간을 역행하지 않는다. 외부 kinematic 등으로 복구가 불가능한 상태는 외부 조건 해결을 기다리는 계약이다.
- 다른 플랫폼/빌드와 장시간 스트레스, Dimension Controller의 모든 Domain/Scene Reload 조합은 이번에 재실행하지 않았다. 과거 Task 013의 World Projection Reload 검증을 Dimension Controller 전체의 동일 검증으로 확대 해석하지 않는다.
- 최우선 후속 연출은 미확정 물리 X 이동과 카메라/플레이어 표시의 동기화다. 기존 Warp를 앞당길 경우 취소 시 카메라 복원도 필요하다. 렌더 proxy로 확정 전 표시를 유지하는 대안도 별도 설계한다.
- 서로 다른 깊이 전체의 Perspective/Orthographic 변화는 피사체 Lens 보정만으로 연속화되지 않는다. 필요하면 별도 화면 전환/합성으로 다룬다. 이번에는 새로운 연출을 구현하지 않았다.

5-5의 **기술 구현과 자동 통합 검증은 완료 가능**하다. 현재 범위의 기능 결함으로 확정할 새 재현은 없으며, 사람의 조작감/카메라 품질 승인은 위 직접 검증 후 별도로 판단한다. 시각적 불연속이 조작을 방해하는 구체적 사람이 조작한 재현이 확보되면 그 조건에 한정해 최소 수정과 재현 테스트를 추가한다.

### 최종 실행 결과와 완료 기준

최종 전체 실행 ID는 `3fb1095b03c74eab95dd6e26f9566500`, 소요 시간은 **105.76초**, 결과는 **728/728 통과**다. EditMode와 PlayMode를 함께 실행했으며 전체 실행 횟수는 1회다. 실패/건너뜀/불확정 0개, 기존 fullName 누락/추가 0개다. [FullResults.json](../Logs/Task018/FullResults.json), [CoverageMap.json](../Logs/Task018/CoverageMap.json)이 근거다. 기존 경계 34개, 목표 접촉 28개, 카메라 씬 26개와 속도 전환 11개를 포함하며 개별 fixture는 중복 합산하지 않는다.

최종 Console은 **오류 0개, 경고 0개, compilationFailed=false**다. 시작 cursor=0/session=`4b304732d6524b1cb571aaa29b43829c` 이후 기록을 읽었으며 Console을 비우지 않았다. [ConsoleFinalStatus.json](../Logs/Task018/ConsoleFinalStatus.json), [ConsoleSinceStart.json](../Logs/Task018/ConsoleSinceStart.json)을 참고한다.

최종 Editor는 PlayMode 정지, sceneDirty=false, autoTick=false, runInBackground=false로 시작 상태를 복원했다. 출력 Camera/Brain/Coordinator 각 1개와 CinemachineCamera 2개를 유지했고, 활성 전환/소유 예외/생성 Projection 잔존은 0개다. Play 종료 후 프로젝트의 ContactEvent/ContactModify/CCD 및 Coordinator Brain 구독도 모두 0개다. [FinalResources.json](../Logs/Task018/FinalResources.json), [EditorFinal.json](../Logs/Task018/EditorFinal.json)에 기록했다.

Git 없이 시작 해시와 대조해 검사 대상 224개 중 **이 문서 외 223개가 동일**, Runtime/테스트/씬 변경 및 추가/삭제 0개를 확인했다. 기존 문서 본문 이력 보존과 뒤 공백 0건도 검사했다. [ChangeAudit.json](../Logs/Task018/ChangeAudit.json)에 기록했다. 원본 G: 프로젝트와 Git은 작업하지 않았다. 문서 복원 파일은 `Logs/Task018/Before/DimensionController.md`다.

검증 스크립트와 결과는 Assets 밖의 로컬 `Logs/Task018/`에 남겼다. 기존 테스트 출력 경로는 바꾸지 않았고, 덮어쓰기 전 Task 017-A trace는 `PreviousTask017A/`, 이번 전체 실행 trace는 `FinalSuiteTraces/`에 따로 보존했다. 이 로컬 증거를 공유할 때는 별도로 보존해야 한다. 실행/관측은 설치된 Pipeline의 `scripts.md`, `build-and-compilation.md`, `editor-lifecycle-and-observability.md`, `runtime.md` 및 기존 Cinemachine Brain 연동 계약을 따랐다.

- [x] 기본 양방향 전환과 원본 깊이 정렬
- [x] A/B 및 B/C의 불필요한 경계 롤백 없음과 계획 목표 실제 접촉 유지
- [x] 실제 접지/점프/착지/공중 및 코요테 전환 제한, 버퍼/가변 점프 유지
- [x] 실제 카메라 Blend와 새 입력 제한, 이동 방향과 속도 재해석
- [x] 원본/투영 충돌 분리, 중첩 쌍별 예외 및 실패/취소 복구
- [x] 반복 전환의 상태 일관성과 이벤트/예외/잠금 잔존 없음
- [x] 기존 728개 보존 및 전체 1회 통과, 신규 테스트 0개
- [x] 새 기능 결함 미재현과 알려진 시각 제약 및 후속 개선안 기록
- [x] Unity Console 오류/경고 0개와 Editor 설정 복원
- [x] 기술 문서 갱신 및 사람이 직접 수행할 절차 정리

위 체크는 기술 검증과 절차 정리의 완료를 뜻하며, 아직 하지 않은 사람의 체감 품질 평가를 통과 처리한 것은 아니다.

## Task 020 — 깊이 이동과 카메라 추적 동기화

### 관측 원인과 적용 범위

Unity 6000.7.0f1과 실제 설치된 Cinemachine **6.7.0**의 `CinemachineCamera.OnTargetObjectWarped`, PositionComposer 및 Brain LateUpdate 경로를 확인했다. 기존 위치 배치는 Rigidbody 위치와 렌더 Transform을 새 X로 옮기지만, Coordinator는 물리 전환이 확정될 때까지 Follow Target의 XYZ를 유지했다. 기존 Warp는 **성공 커밋 후 카메라 선택 시점**에만 outgoing Follow와 Cinemachine 추적 상태를 새 깊이로 옮겼다. 따라서 접촉 확인을 기다리는 출력 프레임에서는 플레이어만 새 깊이에 있고 카메라는 이전 깊이에 있었다.

회전한 A의 같은 시작 조건에서 Perspective 카메라와 플레이어 사이의 화면 깊이가 약 7m에서 2.477m로 줄고, 중심은 (0.500, 0.500)에서 (0.837, -0.070)으로 벗어났다. 이것이 해당 조건의 높이 **131.25% 증가**를 일으켰다. Task 017-A/018의 약 129~131% 기록은 보존하며 모든 전환의 공통 수치로 취급하지 않는다. B에서 돌아오는 outgoing Orthographic 카메라는 깊이만 달라져도 중심과 크기는 같았으므로 양방향의 기존 증상이 동일하지도 않았다.

Renderer 표시 전환이나 투영 지형의 새로운 시각 표현은 원인이 아니었다. 이번에도 Renderer, 지형, 플레이어 물리 위치, 접지, 지지 선택, 매핑 및 충돌 예외 규칙은 변경하지 않았다. 전환 성공 전에는 논리 차원과 선택 카메라를 유지한다.

### 비교한 방식과 선택

| 방식 | 실제 비교 결과와 결정 |
| --- | --- |
| A. 기존 성공 확정 시 Warp | 원본 코드에서 9개 조건을 측정한 대조군. 회전한 A의 미확정 깊이 배치에서 중심 거리 0.661884, 높이 +131.25% 재현 |
| B. 물리 배치와 추적 보정 동기화 | 같은 9개 조건에서 기존 Warp의 X 보정을 물리 배치가 렌더 Transform에 나타나는 시점부터 적용. 회전한 A의 해당 중심 거리 약 6e-8, 높이 변화 절댓값 약 0.000014%로 감소. **최종 적용** |
| C. 화면 평면의 위치 보정 | 기존 코드에서 물리 변위의 카메라 화면 평면 성분만 Follow와 추적 상태에 반영하는 최소 시제품을 비교. 회전한 A의 중심 거리는 약 1.23e-7로 작아졌으나 높이는 **186.45% 증가**. 중심만 맞추는 이 시제품은 채택하지 않음 |

C는 모든 화면 기반 보정 방식의 가능성을 배제한 실험이 아니다. 해당 시제품은 성공 확정 전 구간만 비교했고 커밋 전에 임시 보정을 해제했다. 거리 및 Lens까지 함께 관리하는 별도 화면 정합 시스템을 추가할 필요 없이 B가 핵심 문제를 해결하므로 범위를 확장하지 않았다. [ScreenPlaneCandidateSummary.json](../Logs/Task020/ScreenPlaneCandidateSummary.json)에 결과를 보존했다.

### Warp 및 물리, 카메라 실행 순서

변경 Runtime은 `DimensionCameraCoordinator.cs` 한 파일이다. 같은 Controller의 `DimensionPhysicsTransition.HasAppliedPhysics`와 `ActiveTransition`을 읽어 실제 배치 적용 구간을 관찰한다. 카메라에서 물리 전환을 시작하거나 성공시키지 않는다.

1. 요청 승인 후 Controller는 Transitioning이며 현재 차원과 카메라를 유지한다.
2. 기존 물리 실행기가 목표 X에 배치하고 실제 목표 접촉을 기다린다.
3. Coordinator의 Update와 Brain보다 앞선 LateUpdate에서 **렌더 플레이어 Transform의 X와 선택된 Follow X의 차이**를 구한다. Follow에 이 차이를 반영하고 `OnTargetObjectWarped`로 Cinemachine의 추적 이력도 같은 양만큼 옮긴다. Y/Z 프레이밍은 미확정 구간 동안 기존처럼 유지한다.
4. 실제 접촉 확인과 성공 조건은 기존 실행기 및 Controller가 판단한다. 성공 후 기존 우선순위 선택, incoming `PreviousStateIsValid=false`, EaseInOut Blend를 수행한다.
5. 성공 또는 롤백 다음 관측에서 한 번 더 실제 렌더 깊이에 맞춘 뒤 정상 추적으로 돌아간다. 실패/취소 시 복구된 플레이어 깊이를 따라 되돌아가며 카메라 차원 전환을 시작하지 않는다.
6. 실제 Brain 평가 및 Blend 완료를 쓰는 기존 요청 Gate가 제한을 해제한다. 고정 대기 시간은 추가하지 않는다.

보정은 매번 절대 깊이의 차이로 계산하므로 같은 프레임에 Update와 LateUpdate가 실행되어도 중복 가산하지 않는다. `compensatingPhysicalDepth`는 복구 후 마지막 관측을 위한 카메라 내부 표식이며 새 차원 상태머신이 아니다. 평소 3D 이동은 기존 Follow 및 damping 경로를 사용한다. 비활성화 때 표식을 해제하고 재활성화는 기존 현재 차원 동기화와 incoming 초기화를 따른다.

**정착한 2D 카메라**의 Follow X=0, 카메라 X=설정 거리 7, 오른쪽 +Z/위 +Y/전방 -X는 유지한다. 미확정 2D→3D 배치에서는 outgoing 2D Follow와 카메라에 임시 깊이 오프셋이 있을 수 있다. 따라서 과거의 “2D Follow는 항상 X=0”은 정착 상태에 대한 규칙이며 이 짧은 보정 구간에는 적용하지 않는다. 논리 차원, 물리 위치와 지원 규약은 바꾸지 않았다.

### Lens 및 거리 대안 비교

기존 값은 3D FOV=55도, 2D Orthographic Size=3.65, 거리=7m다. 기존 숨은 Lens 값 정합 계산도 유지했다. 다음은 회전한 A의 3D→2D와 B의 2D→3D에서 별도 개발 계측으로만 변경한 값이다. 아래 수치는 화면 높이의 **시작 대비 끝 변화 / 전체 구간 최대 인접 출력 프레임 변화 절댓값**이다.

| 설정 대안 | A 3D→2D | B 2D→3D |
| --- | --- | --- |
| 기존 Lens 및 거리 | +4.768% / 2.419% | -4.551% / 2.481% |
| 3D FOV=53도 | +0.343% / 2.463% | -0.342% / 2.526% |
| 2D Size=3.82 | +0.105% / 2.466% | -0.105% / 2.528% |
| 3D 거리=6.7m | +0.260% / 2.464% | -0.259% / 2.526% |
| 시작 높이를 한 번 맞춤 | 약 0% / 2.466% | 약 0% / 2.529% |

시작 높이 정합은 A에서 목표 Size≈3.82403, B에서 목표 FOV≈52.8434도를 사용했다. 시작/끝 크기 차이는 줄지만, 남은 투영 모드 전환 프레임의 변화는 기존보다 줄지 않았다. 임의 시점마다 사용자 FOV/Size를 덮어쓰는 수명 관리도 필요해진다. **최종 Lens와 씬 설정은 기존 값을 유지**했다. 물리 배치 시 생기던 큰 크기 급변은 B의 깊이 동기화만으로 완화했다. [LensStudy.json](../Logs/Task020/LensStudy.json), [LensStudySummary.json](../Logs/Task020/LensStudySummary.json)에 실험 결과를 보존했다.

### 동일 조건의 전후 측정

Assets 밖의 [MeasureCamera.cs](../Logs/Task020/MeasureCamera.cs)를 실제 개발 씬에서 실행했다. 각 조건을 같은 시작 Rigidbody 위치, 지정 속도, yaw/pitch로 맞추고 실제 PhysX 접촉과 기존 실행기의 배치/성공 확인을 사용했다. 시작 좌표/속도/각도의 전후 차이는 9개 모두 0이다. 제어 측정에서는 Motor/InputReader를 끄고 실행기 단계를 명시적으로 진행해 **미확정 물리 배치와 성공 확정**을 분리했다. 별도의 실제 자동 입력 검증은 다음 절에 기록한다.

요청 직전, 배치 직전, 배치 직후, 성공 확정 직전/직후의 수동 상태와 `CameraUpdatedEvent`의 실제 Brain 출력 프레임을 따로 기록했다. 품질 수치는 **Brain 출력 후 프레임만** 사용한다. 배치 API 직후 아직 Brain이 평가하지 않은 내부 상태를 화면 점프로 합산하지 않는다. 화면 중심은 렌더 Transform의 정규화 viewport XY 거리, 높이는 같은 Transform의 월드 Y±1m 두 점 투영 차이다. 실제 모델 픽셀 높이/가림 또는 사람이 본 자연스러움을 측정한 것은 아니다. 출력 프레임 수는 실행 스케줄에 따라 달라지므로 작은 최대 프레임 차이의 변동을 개선 효과로 과장하지 않는다.

| 조건 | 깊이 배치 중심 거리 전→후 | 같은 순간 높이 변화 전→후 | 전체 구간 최대 높이 프레임 변화 전→후 |
| --- | --- | --- | --- |
| A 기본, X=-5, Z=-2.25, yaw=-90, pitch=18 | 0.661126 → 약 3e-8 | +146.30% → 0% | 146.30% → 1.23% |
| A 회전, 같은 위치, yaw=-72, pitch=18 | 0.661884 → 약 6e-8 | +131.25% → 약 0% | 131.25% → 2.42% |
| B 복귀, 2D Z=0 → X=5 | 약 3e-8 → 0 | 0% → 0% | 2.47% → 2.48% |
| C 복귀, 2D Z=3 → X=-10 | 약 6e-8 → 0 | 0% → 0% | 2.48% → 2.48% |
| A/B, 3D B 깊이5, Z=-1.5 → 2D | 0.142312 → 0 | -36.81% → 약 0% | 58.26% → 2.42% |
| A/B, 2D A 선택, Z=-1.5 → 3D | 약 6e-8 → 0 | 0% → 0% | 2.48% → 2.48% |
| B/C, 3D C 깊이-10, Z=1.5 → 2D | 1.603641 → 약 6e-8 | 주석 참조 → 약 0% | 주석 참조 → 2.42% |
| B/C, 2D B 선택, Z=1.5 → 3D | 약 6e-8 → 0 | 0% → 0% | 2.48% → 2.48% |
| A 회전 및 초기 Z속도3m/s | 0.661884 → 약 6e-8 | +131.25% → 약 0% | 131.25% → 1.47% |

B/C의 기존 미확정 3D→2D에서는 viewport Z≈-2.045로 플레이어 기준점이 카메라 뒤였다. 그때 산출된 절댓값 높이 +412.84%를 실제 보이는 플레이어 크기로 해석하지 않는다. 개선 후 viewport Z≈7이며 같은 배치 순간의 중심과 크기가 유지됐다. 경계에서 대표 SupportSurface가 다른 원본을 선택해도 계획한 목표의 실제 접촉이 남아 있으면 성공하는 Task 016-B 규칙은 그대로다.

카메라 최대 월드 이동은 원본 깊이에 따라 여전히 **약 5m 또는 10m**다. 이것은 플레이어와 추적 좌표계를 함께 옮기는 보정이며 이동량 자체를 실패로 판단하지 않는다. 회전한 A의 최대 인접 회전은 전 약 0.334도, 후 약 0.401도이며 지속 Blend 중의 작은 회전이다. 고정 시간 간격 측정은 아니므로 이를 회전 품질의 우열로 판정하지 않는다. 9개 모두 이동 기준 불일치 0, 기준 회전 최대 변화 측정값 0도다. 개선 후에도 이동 조건의 정상적인 화면 내 이동과 deadzone은 남는다.

원시 전후 기록은 [Baseline.json](../Logs/Task020/Baseline.json), [Synchronized.json](../Logs/Task020/Synchronized.json), 집계는 [BeforeAfterComparison.json](../Logs/Task020/BeforeAfterComparison.json), [SynchronizedSummary.json](../Logs/Task020/SynchronizedSummary.json)이다. 과거 Task 017-A/018 진단 로그를 덮어쓰지 않았다.

### 실제 자동 입력, 실패/취소 및 회귀 검증

[VerifyIntegration.cs](../Logs/Task020/VerifyIntegration.cs)는 Task 018의 검증 경로를 재사용하고 출력만 Task020으로 분리했다. 실제 Input System의 가상 Keyboard/Mouse와 자동 FixedUpdate/PhysX/Brain을 사용했으며 사람이 직접 플레이한 것은 아니다.

- **4717프레임**, 승인 전환 **16회 모두 성공**, 정상 공중 거부 2회, 예상하지 못한 롤백 0회다. 이동/점프/착지/B 깊이 복귀, B에서 정지 왕복 6회, 다른 A 깊이 복귀와 Overlap C 이탈을 포함한다.
- 커밋 목표 깊이와 정지 왕복 위치의 최대 오차는 각각 측정값 **0m**다. 검사 허용치는 0.0001m이며 장시간/모든 조건의 영 오차 보장은 아니다. Blend 중 이동 기준 최대 변화도 측정값 0도다.
- E 유지 후 Blend 종료 시 자동 재전환이 없고 다음 새 누름은 허용됐다. 실제 발판 끝에서 코요테 기회가 남은 약 4.39ms 시점에도 E는 NotGrounded로 거부됐으며 Y≈0.466m까지 정상 낙하했다.
- Coordinator/InputReader의 두 차례 재활성화 후 입력 및 Brain 구독은 각각 1→1, 중복 0개다. 중첩 쌍만 무시하고 실제 지지를 보호했으며 완전 이탈 후 소유 쌍 0개와 native IgnoreCollision=false를 확인했다. [LiveIntegration.json](../Logs/Task020/LiveIntegration.json)이 상세 근거다.
- 실패/취소 시 물리 위치 및 속도 스냅샷의 정확 복구를 유지하고, 임시 카메라 깊이 보정도 복구함을 기존 테스트에 추가했다. 별도 [InterruptedMeasurement.json](../Logs/Task020/InterruptedMeasurement.json)에서도 두 경우 모두 위치 스냅샷과 추적 기준 복구 오차 측정값 0, Blend 없음이었다.

신규 테스트는 양방향의 **미확정 깊이 배치 프레이밍**을 검증하는 `UncommittedDepthPlacementPreservesFramingInBothDirections` 1개만 추가했다. 기존 실패/취소 2개는 `...RestoresCompensatedCameraAndTrackingAnchor`로 이름을 바꾸고 임시 보정과 복구 후 화면/기준을 검증하도록 보강했다. 기존 비활성화 테스트에 Blend 도중 비활성화/재활성화 경로를 포함했다. 기존 물리 복구 및 접촉 재확인, 재요청 조건 Assert는 보존했다.

카메라 집중 실행은 최초 27개 중 26개 통과, 신규 복구 후 좌표의 완전 일치 Assert 1개 실패였다. 복구 뒤 정상 추적이 재개되는 좌표 비교는 0.0001m와 실제 렌더 플레이어 위치를 함께 확인하도록 바꿨으며, 물리 스냅샷의 정확 일치 기준은 유지했다. 관련 실패/취소 2개만 재실행해 2/2 통과했다. [FocusedCameraTests.json](../Logs/Task020/FocusedCameraTests.json), [FocusedRecoveryRetest.json](../Logs/Task020/FocusedRecoveryRetest.json)에 최초 실패도 보존했다.

최종 전체 실행은 **729/729 통과**, EditMode **353/353**, PlayMode **376/376**이다. 기존 728개는 두 복구 테스트의 이름 대응을 포함해 모두 보존했고 신규 1개만 추가했다. 실패/건너뜀/불확정 0개이며 최종 전체 실행은 **1회**, **105.60초**, ID는 `1f2cbd691e0848489fd5a42cd19cac7f`다. 카메라 씬 27개, 경계 진단 34개, 목표 접촉 28개, ProjectionContactFilter 물리 35개도 모두 통과했다. [FullResults.json](../Logs/Task020/FullResults.json)과 [ChangeAudit.json](../Logs/Task020/ChangeAudit.json)에 결과 및 기존 테스트 대응을 보존했다.

Console을 비우지 않고 시작 cursor=0/session=`72c016c2d8f24e78b5fb737d6403fb75`부터 확인했다. **오류 0개, 경고 0개, compilationFailed=false**다. [ConsoleSinceStart.json](../Logs/Task020/ConsoleSinceStart.json), [ConsoleFinalStatus.json](../Logs/Task020/ConsoleFinalStatus.json)이 근거다.

최종 Editor는 PlayMode 정지, sceneDirty=false, autoTick=false, runInBackground=false다. Camera/Brain/Coordinator 각 1개와 CinemachineCamera 2개를 유지했고, 활성 요청/소유 충돌 예외/생성 Projection 잔존/프로젝트 물리 및 Brain 구독은 모두 0개다. [FinalResources.json](../Logs/Task020/FinalResources.json), [EditorFinal.json](../Logs/Task020/EditorFinal.json)을 참고한다.

시작 해시 266개와 비교해 변경은 **Coordinator Runtime, CameraSceneTests, 이 문서의 3개 파일**이며 나머지 263개는 동일하다. Assets/Docs/ProjectSettings/Packages 추가 및 삭제는 0개, 씬/프리팹/설정/Lens 자산 변경은 0개다. 기존 진단 로그 2006개와 이 문서의 과거 본문 보존도 확인했다. 새 계측 스크립트와 결과는 Assets 밖 로컬 `Logs/Task020/`에만 남겼다. 원본 G: 프로젝트와 Git은 작업하지 않았다.

자동 검증과 최소 카메라 수정의 근거는 확보돼 **PR 준비 가능**하다. 사람의 최종 조작감/카메라 품질 확인은 아래 절차로 별도 수행해야 한다. 이번 작업에서 PR 생성이나 Git 작업은 수행하지 않았다.

### 남은 시각적 한계와 직접 플레이 절차

큰 물리 배치 프레이밍 급변은 완화했지만, **Perspective/Orthographic 모드는 Blend 중 한 시점에 전환**된다. 회전한 A와 B의 해당 프레임 높이 변화 약 2.4~2.5%, 시작/끝 높이 차이 약 +4.77%/-4.55%는 남는다. 모든 깊이의 지형을 같은 화면 크기와 원근감으로 동시에 맞출 수 없다. 월드에 고정된 배경의 시차, 가림, 깊이 이동에 따른 구도 변화도 남으며 이 계측은 픽셀 가림 품질을 평가하지 않았다. 새로운 Lens 시스템, 합성/디졸브, Renderer 변경 또는 Blend 시간 연장으로 숨기지 않았다.

사람이 다음 항목을 직접 확인해야 한다. 이번 자동 검증으로 체감 품질 승인을 대신하지 않는다.

1. `Prototype_DimensionTransition`을 열어 3D A에 착지하고 E로 2D 진입한다. 기본 시점과 좌우로 회전한 시점에서 중심 이탈, 크기 급변, 배경 시차를 비교한다.
2. 2D에서 B 중앙으로 이동한 뒤 3D 복귀한다. X=5 깊이 정렬과 카메라 기준 이동, 속도 방향의 직관성을 살핀다. C 복귀의 더 큰 깊이 차이도 확인한다.
3. A/B와 B/C 경계에서 정지, 이동, 반대 입력으로 양방향 전환한다. 실제 지지를 유지할 때 되돌아오는지와 발판 식별이 어려워지는 조건을 구분해 기록한다.
4. E를 Blend 이후까지 유지해 자동 재전환이 없음을 보고, 떼었다가 Blend 직후 새로 누르면 반응하는지 확인한다. 이동하면서 시점 Blend가 이동 기준을 흔드는지도 체감한다.
5. B에서 여러 번 왕복해 카메라 중심이 누적 이동하는지 살피고, PlayMode의 Coordinator를 Blend 도중 껐다 켜서 현재 차원 추적과 입력 복귀를 확인한다. Runtime 상태를 씬에 저장하지 않는다.
6. 최종 2D 축/수평 및 수직 deadzone, 점프/착지와 실제 끝 낙하의 조작감, 원근 전환 중 지형과 플레이어의 가림을 확인한다. 체감상 문제가 남으면 위치, yaw/pitch, 이동 입력, 방향 및 발판 ID를 함께 기록한다.

자동 검증은 현재 Windows Editor와 지원하는 정적 Box 지형/개발 씬 범위다. 다른 플랫폼/빌드, 복잡한 동적 지형 및 장시간 스트레스는 이번 결과에 포함하지 않는다.

## Task 021 — 3D 기본 방향 및 복귀 정책

### 기본 방향과 실제 좌표 근거

기존 3D 기본값은 Yaw=-90도, Pitch=18도로, 수평 방향이 2D 카메라와 같았다. **새 3D 기본값은 Yaw=0도, Pitch=18도**다. 거리 7m와 수직 회전 제한 -10~45도, 수평 자유 회전은 유지했다. 2D의 오른쪽 +Z, 위 +Y, 전방 -X 및 Orthographic 축은 변경하지 않았다.

여기서 “왼쪽 90도”는 **2D 카메라 위치(+X)에서 화면 왼쪽(-Z)으로 플레이어 주위를 도는 위치 변화**로 해석했다. Unity Yaw의 부호를 감으로 정하지 않고, 실제 Brain 출력에서 -90/0/-180도 후보를 비교했다. -90→0은 Yaw +90도이며, 카메라는 -Z 쪽에서 진행 방향 +Z를 바라본다. 반대 후보 -180도는 +Z 쪽에서 -Z를 바라보고 +X를 화면 왼쪽에 표시하므로 채택하지 않았다.

| 후보 | 플레이어 기준 카메라 위치, 약 m | 수평 전방 | 화면 오른쪽 | 플레이어의 +Z 1m 투영 |
| --- | --- | --- | --- | --- |
| 기존 -90도 | (+6.657, +2.163, 0) | -X | +Z | viewport X≈0.577, 깊이≈7.000 |
| **선택 0도** | (0, +2.163, -6.657) | +Z | +X | viewport X≈0.500, Y≈0.537, 깊이≈7.951 |
| 반대 -180도 | (0, +2.163, +6.657) | -Z | -X | viewport Y≈0.451, 깊이≈6.049 |

선택 방향에서는 +Z 진행이 화면 안쪽으로, 원본 깊이 +X가 화면 오른쪽으로 보인다. 같은 카메라에서 플레이어의 +X 1m는 viewport X≈0.577이다. Pitch=18도로 위에서 비스듬히 내려다보는 Perspective 시점이며, yaw까지 별도의 대각 각도로 비틀지 않았다. 개발 씬 저장 미리보기의 카메라 위치는 플레이어 초기 높이 2.5 기준 **(-5, 4.663, -8.907)**, 착지 후 실제 출력은 약 **(-5, 3.163, -8.907)**, Euler=(18, 0, 0)이다. 실제 출력에는 기존 추적 damping에 따른 작은 잔여 차이가 있다.

[BeforeDirections.json](../Logs/Task021/BeforeDirections.json), [AfterDirections.json](../Logs/Task021/AfterDirections.json)에 후보별 축, 실제 카메라 위치, 플레이어와 원본 A/B/C의 투영 좌표를 보존했다. 이는 자동 좌표 검증이며 사람이 화면을 보고 평가한 결과는 아니다. A 시작점에서 B 중심의 viewport X≈1.063도 기록됐으므로, 현재 개발 씬의 모든 발판이 기본 화면에 동시에 들어온다고 주장하지 않는다.

### 두 복귀 정책과 Inspector

`Prototype_DimensionTransition`의 **Dimension Cameras → DimensionCameraCoordinator**에서 설정한다.

| Inspector 필드 | 저장 기본값 및 적용 시점 |
| --- | --- |
| `Default Yaw` | 0도. 최초 초기화와 기본 시점 복귀의 수평 각도 |
| `Default Pitch` | 18도. 기존 Min/Max Pitch 범위로 제한 |
| `Return Policy` | **Keep Last View** 기본값. **Return To Default**로 비교 가능 |
| `Distance`, `Minimum Pitch`, `Maximum Pitch`, `Blend Seconds` | 기존 7m, -10도, 45도, 0.35초 유지 |

| 정책 | 구현과 장단점 |
| --- | --- |
| **KeepLastView, 기본값** | 기존 yaw/pitch 자체를 마지막 자유 회전 상태로 재사용한다. 2D에서는 Look을 무시하고, 3D 복귀 시 기존 각도로 Blend한다. 사용자가 관찰한 방향을 유지하지만 매 복귀의 구도가 일정하지 않을 수 있다. 별도 마지막 시점 복사본을 만들지 않았다. |
| **ReturnToDefault** | 실제 2D→3D 성공 뒤 기본 yaw/pitch를 적용하고 그 시점으로 Blend한다. 복귀 구도가 일정하지만 사용자가 돌려 둔 시점은 초기화된다. 3D 진입 후 자유 회전은 계속 가능하다. |

기본값과 실제 회전 상태를 분리했다. `FormerlySerializedAs("yaw"/"pitch")`로 기존 직렬화 각도 설정을 새 기본값 필드로 읽을 수 있게 했으며, 개발 씬은 명시적으로 Default Yaw=0으로 저장했다. 첫 초기화에만 기본값을 적용하므로 동일 Coordinator를 껐다 켜도 KeepLastView의 회전은 보존된다. 마지막 회전은 현재 컴포넌트 수명의 상태이며 게임 재시작용 저장 데이터는 아니다.

Play 중 설정만 바꿔 정책을 비교할 수 있다. 기본값을 편집해도 현재 3D 시점을 즉시 강제 회전시키지 않으며, ReturnToDefault의 다음 성공 복귀에 적용한다. 비교 설정은 전환이나 Blend가 진행되지 않는 상태에서 바꾼다. Play 중 변경은 종료하면 되돌아가므로 저장 기본값을 바꾸려면 정지한 상태에서 편집한다. 별도 디버그 UI는 추가하지 않았다.

### 이동 기준, 물리 성공 및 복구와의 관계

Controller/물리 실행기/위치 배치/충돌 예외 코드는 수정하지 않았다. Coordinator는 기존의 커밋된 차원과 선택 카메라를 관찰한다. ReturnToDefault라도 미확정 배치 중에는 저장한 자유 회전 각도를 바꾸지 않으므로 실패/취소는 원래 각도와 카메라를 유지한다.

물리 실행기는 속도 재해석 결과를 **배치 단계에서 미리 계산해 실제 접촉 확인 후 커밋**한다. 따라서 ReturnToDefault의 2D→3D 속도 계산에는 기본 Yaw의 목표 right를 사용하되, 이 계산만으로 실제 yaw/pitch를 바꾸지는 않는다. 실제 성공 뒤 Update와 Motor보다 앞선 FixedUpdate에서 기본 각도와 안정된 이동 reference를 맞춘다. 여러 FixedUpdate가 연속 실행돼도 이동이 재개될 때 이전 Yaw를 쓰지 않게 한 것이다. 새로운 차원 상태머신이나 물리 완료 이벤트는 추가하지 않았다.

기본 Yaw=0에서 실제 입력 검증 결과는 **W=+Z, S=-Z, D=+X, A=-X**다. 자유 회전하면 기존 PlayerMotor의 수평 카메라 기준 계산에 따라 갱신된다. 2D A/D=월드 -Z/+Z는 유지한다. 이동 기준은 Main Camera의 중간 Blend 회전과 계속 분리돼 있다. 기본 복귀 계측에서 Yaw 45→0으로 의도된 목표 기준 변경은 한 번 발생했지만, 그 뒤 실제 Blend 출력 구간에서는 기준 회전 성분 변화 측정값이 0이었다. KeepLastView와 두 원본 깊이 복귀에서도 Blend 중 기준 변화는 0이었다. [BlendMovementBasis.json](../Logs/Task021/BlendMovementBasis.json)을 참고한다.

### 90도 시점 변경에서 발견한 Blend 회귀 및 최소 설정 보완

방향만 변경한 첫 관련 실행은 **51/53 통과**, 기존 `SuccessfulPhysicsBlendsRealPoseThenSettlesToExactSideAxes`의 기본/회전 2개가 실패했다. 직선 위치 보간이 90도 이상 떨어진 카메라 사이를 잇는 동안 카메라가 플레이어에게 가까워져, 투영 모드 변경에서 높이가 약 **29.35%/40.73%** 급변했다. 기존 8% Assert를 완화하거나 제거하지 않았다.

설치된 Cinemachine 6.7.0의 `CinemachineCamera.md`, `ControllingAndCustomizingBlends.md`와 `CameraState.InterpolatePosition`을 확인하고, **3D Orbit Camera의 Blend Hint에 Spherical Position** 하나를 설정했다. 이는 기존 Tracking/LookAt 대상 주위를 구면 경로로 보간하는 기본 기능이며 양방향 Blend에 적용된다. 별도 보간 코드, Lens 애니메이션, 카메라 충돌 처리나 새 전환 시스템을 만들지 않았다. EaseInOut과 0.35초, 실제 Brain 기반 요청 Gate는 유지한다. [SphericalSceneChanges.json](../Logs/Task021/SphericalSceneChanges.json)에서 이 설정 변경 당시 다른 50개 컴포넌트가 동일했음을 확인했다.

같은 시작 위치/속도/Yaw/Pitch에서 직선과 구면 Blend를 별도 계측했다. 다음은 **전체 전환 구간의 최대 인접 Brain 출력 프레임 높이 변화 절댓값**이며 체감 품질이나 픽셀 가림 평가가 아니다.

| 조건 | 직선 Blend | Spherical Position |
| --- | --- | --- |
| A 기본 Yaw=0, 3D→2D | 29.349% | **0.084%** |
| A 회전 Yaw=18, 3D→2D | 40.729% | **0.110%** |
| B 복귀, 마지막 Yaw=18 유지 | 68.733% | **0.118%** |
| C 복귀, 마지막 Yaw=18 유지 | 68.672% | **0.108%** |
| B 복귀, 마지막 Yaw=45 → 기본0 | 41.555% | **0.078%** |

모든 비교 조건의 초기 위치/속도/각도는 같고, 프레임 수는 실제 스케줄에 따라 다르다. Task 020의 미확정 깊이 배치 구간은 개선 후에도 중심 거리 0~약 6e-8, 높이 변화 측정값 0%였다. 약 5m/10m 월드 Warp는 정상적인 깊이 좌표 보정으로 유지된다. 기존 FOV=55도, Size=3.65, 거리=7m는 바꾸지 않았다. [Linear.json](../Logs/Task021/Linear.json), [Spherical.json](../Logs/Task021/Spherical.json), [FramingComparison.json](../Logs/Task021/FramingComparison.json)이 근거다. Task 020의 수치는 당시의 작은 각도와 직선 경로 결과로 보존한다.

### 관련 테스트 및 검증 범위

수정 전 관련 테스트는 **49/49 통과, 47.94초**였다. 핵심 신규 테스트는 다음 **4개**이며 모두 기존 CameraScene fixture를 재사용한다.

1. `DefaultThreeDViewShowsForwardProgressAndUsesCameraRelativeWasd`: 저장 기본 시점, +Z/+X 투영 방향, 실제 WASD 속도 방향과 접지 유지.
2. `KeepLastViewPreservesOrbitAcrossReturnsAndCoordinatorReenable`: 자유 회전의 Yaw/Pitch, 다른 기본값 편집에도 마지막 시점 유지, 두 차례 왕복과 재활성화.
3. `DefaultReturnUsesConfiguredAnglesAndTargetVelocityBeforeTheBlend`: Inspector 기본값 30도/20도 복귀, 미확정 각도 보존, 실제 속도 커밋과 목표 이동 기준, Blend Gate와 이후 자유 회전 및 재복귀.
4. `DefaultReturnFailureAndCancellationKeepTheRetainedOrbitAndSideCamera`: 2D→3D 실패 및 취소의 물리 스냅샷/시점/프레이밍 복구와 재요청 가능.

기존의 특정 방향을 전제로 한 이동 테스트 2개는 목표 Yaw=0, 경계 왕복 테스트 1개는 Yaw=-90을 명시했다. 기본값에 우연히 의존하던 준비만 고쳤고 기존 Assert를 약하게 바꾸지 않았다. 2D 축, 자유 회전 제한, 반대 입력, 속도 재해석, Task 017-A Gate/비활성화/중단, Task 020 양방향 미확정 보정 및 실패/취소는 기존 사례를 재사용했다. A/B 및 B/C 경계는 기존 카메라 연동 왕복 테스트에서 확인했다.

최종 관련 실행은 **53/53 통과, 56.65초**, EditMode 카메라 수학 22개와 PlayMode 카메라 씬 31개다. ID=`73cd13c528424624b529d9d8b2ff88ec`. 실패/건너뜀/불확정 0개다. [BaselineCameraResults.json](../Logs/Task021/BaselineCameraResults.json), [CameraResultsAttempt1.json](../Logs/Task021/CameraResultsAttempt1.json), [CameraResultsFinal.json](../Logs/Task021/CameraResultsFinal.json)에 전후 결과와 최초 회귀 실패를 보존했다.

초기 씬 설정 도구의 폐기된 API 호출을 수정하는 동안 잘못된 설정으로 시작한 실행 1회는 취소했다. 그 뒤 씬 저장 완료를 확인하고 위 관련 실행을 진행했다. 해당 도구는 Assets 밖에 있으며 Runtime에 계측 코드를 넣지 않았다.

이번 작업은 소규모 카메라 변경이므로 전체 테스트는 실행하지 않았다. 기존 729개 전체 통과는 **Task 020의 기준 결과**이며 이번 작업의 전체 통과 결과로 표현하지 않는다. 신규 4개를 포함한 전체 등록 수와 최종 Console 및 파일 범위 검사는 아래 마무리 기록을 따른다. PR 최종 준비 때 전체 회귀 실행이 필요하다.

### 직접 플레이 비교와 기획 원칙

1. 개발 씬을 열고 Dimension Cameras의 Return Policy가 Keep Last View인지 확인한다. Default Yaw=0, Default Pitch=18, 거리=7을 두고 Play한다.
2. A에 착지한 뒤 +Z가 화면 안쪽으로 이어지고 +X 깊이가 화면 오른쪽으로 구분되는지 살핀다. WASD와 자유 회전으로 이동 기준이 시점에 맞게 바뀌는지 확인한다.
3. E로 2D 진입 후 B 중앙으로 이동하고 3D 복귀한다. 처음 기본 방향이 유지되는지 본다. 마우스로 수평 및 수직 시점을 바꾸고 2D를 다녀온 뒤 마지막 각도로 돌아오는지 비교한다.
4. 2D에서 전환/Blend가 끝난 상태로 Return Policy를 Return To Default로 바꾼다. 3D로 돌아올 때 기본 시점으로 Blend하는지 확인한다. 다시 자유 회전한 뒤 왕복해도 기본 각도로 돌아와야 한다.
5. 두 정책에서 이동 중 복귀와 반대 입력, E 유지 및 Blend 종료 직후 새 누름, A/B 및 B/C 경계 왕복을 비교한다. 카메라 구면 경로의 자연스러움, 배경 시차, 플레이어 시인성과 조작 방향의 직관성을 직접 평가한다. Play 중 변경을 씬에 저장하지 않는다.

**추천 기본 정책은 KeepLastView**다. 사용자가 공간을 관찰한 방향을 존중하며, 일관된 복귀 구도가 필요한 경우 ReturnToDefault로 비교한다. 필수 공간 퍼즐의 정답을 특정 자유 회전 각도에 숨기거나, 필수 풀이에 카메라 회전을 강요하지 않는다는 원칙을 따른다. 기본 시점에서 필요한 정보가 읽히도록 향후 레벨과 퍼즐을 설계하며, 이번에는 실제 퍼즐을 구현하지 않았다.

남은 범위는 사람의 조작감/구면 경로 품질 확인과 PR 전 전체 회귀다. 원근 투영 방식 자체의 차이, 화면 밖 지형 및 배경 가림은 여전히 별도 평가 대상이다. 자동 좌표와 입력 검증을 사람의 직접 플레이 완료로 간주하지 않는다.

### 최종 파일 및 Editor 확인

변경 파일은 **DimensionCameraCoordinator.cs, Prototype_DimensionTransition.unity, DimensionCameraSceneTests.cs, 이 문서**의 4개다. 시작 해시 266개 중 나머지 262개는 동일하며 Assets/Docs/ProjectSettings/Packages 파일 추가 및 삭제는 0개다. PlayerMotor, GroundDetector, World Projection, 위치 정렬, 물리 실행기 및 충돌 예외 코드는 동일하다. Task 020 Warp 구간과 Task 017-A 요청 Gate 구간의 소스, 기존 카메라 Assert와 과거 문서 본문도 보존했다. Git 작업은 수행하지 않았다.

씬의 동작 관련 변경은 기본 각도/정책, Main/3D 카메라 및 이동 기준의 미리보기 Transform, 3D 카메라의 Spherical Position 설정이다. 저장 과정에서 Cinemachine의 측면 카메라 `m_StreamingVersion`이 0→20241001로 자동 갱신됐고, 해당 컴포넌트는 이 메타데이터 한 줄 외에 동일하다. 출력 Main Camera에 따라 기록됐던 파생 Lens 값은 기존 저장값으로 복원해 출력 Camera 컴포넌트 전체가 시작 파일과 같음을 확인했다. 지형과 플레이어 설정, 측면 카메라 축/거리/Lens/deadzone은 변경하지 않았다. [ChangeAudit.json](../Logs/Task021/ChangeAudit.json)에 원본 테스트 대응과 씬 객체별 검사 결과를 기록했다.

현재 테스트 등록 수는 **733개, EditMode 353개/PlayMode 380개**다. 기존 729개의 fullName 누락/이름 변경은 없고 새 4개만 추가됐다. 이는 실행 없는 목록 검사이며, 이번 실제 통과 결과는 위 관련 **53/53**이다.

최종 Console은 **오류 0개, 경고 0개, compilationFailed=false**다. Console을 비우지 않고 시작 cursor=30/session=`72c016c2d8f24e78b5fb737d6403fb75` 이후 기록을 확인했다. [ConsoleSinceStart.json](../Logs/Task021/ConsoleSinceStart.json), [ConsoleFinalStatus.json](../Logs/Task021/ConsoleFinalStatus.json)이 근거다.

최종 상태는 PlayMode 정지, sceneDirty=false, autoTick=false, runInBackground=false다. Camera/Brain/Coordinator 각 1개와 CinemachineCamera 2개를 유지하며 활성 요청, 소유 예외, 생성 Projection 잔존 및 프로젝트 물리/Brain 구독은 0개다. [FinalResources.json](../Logs/Task021/FinalResources.json), [EditorFinal.json](../Logs/Task021/EditorFinal.json)에 기록했다. 사용한 설치 Pipeline 문서는 `commands/scripts.md`, `commands/build-and-compilation.md`, `commands/scenes.md`, `commands/editor-lifecycle-and-observability.md`, `commands/runtime.md`다. 새 계측/설정 도구와 결과는 Assets 밖 로컬 `Logs/Task021/`에 보존했다.
