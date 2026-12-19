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
