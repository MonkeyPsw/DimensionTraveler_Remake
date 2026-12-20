# Dimension Controller — 차원 상태 및 전환 요청 관리

Task 014의 구현이다. `DimensionMode`는 실제 게임 차원의 상태 기준을 준비하지만, 이 단계에서 실행 성공은 **테스트 실행 주체의 완료 확인**이다. 실제 플레이어 이동, 물리 표현 교체 또는 카메라 전환의 성공을 의미하지 않는다.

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
    Cooldown --> Ready: 성공 시점부터 제한 시간 경과
```

쿨다운 0이면 성공 직후 Ready로 복귀한다. 요청 거부는 현재 차원과 진행 상태를 변경하지 않는다. 쿨다운 만료와 실행 주체 중단은 `Update`에서 처리하며 새 요청 직전에도 확인한다.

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
- `CanToggle`과 `EvaluateTransition(target)`은 현재 조건을 조회한다. 요청을 제출하거나 결과/선택 이력/쿨다운을 갱신하지 않는다. 시간이 지났더라도 다음 Update 또는 실제 요청에서 쿨다운 만료를 처리하기 전에는 Cooldown으로 조회될 수 있다.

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
