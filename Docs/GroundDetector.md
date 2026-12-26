# GroundDetector — 실제 접지와 지지 발판

Task 016에서는 실제 DimensionPhysicsTransition도 ConfigureGeometry로 이전 차원의 관측을 초기화한다. 새 차원의 실제 충돌 접촉 전에는 접지를 만들어 내지 않으며, 무시 중인 개별 Collider 쌍의 과거 캐시를 제외한다. 법선/상승 속도 기준, 13개 샘플과 선택/히스테리시스는 유지한다. 현재 물리 전환 흐름과 검증은 [DimensionController.md의 Task 016 절](DimensionController.md#task-016--실제-물리-차원-전환-및-중첩-예외)에 정리했다. 아래 Task별 기존 이력은 보존한다.

Task 007~009의 접지/지지 선택, Task 010의 메타데이터 및 Task 012의 투영 접촉 연결을 설명한다. 기준은 Unity 6000.7.0f1의 현재 소스와 씬 설정이다. 이전 Task 010 저장 결과와 Task 012에서 실제 실행한 결과는 구분한다.

## 목적과 상태의 경계

`GroundDetector`는 실제 3D 충돌 접촉에서 현재 지지 가능한 Collider들을 수집하고, 그중 하나를 지지 발판으로 선택한다. SphereCast는 진단용 보조 탐색이다. Rigidbody 이동/점프 속도를 바꾸거나 코요테/버퍼 시간을 소유하지 않는다.

| 상태 | 현재 구현 |
| --- | --- |
| 실제 접지 | `GroundState.IsGrounded`, 선택된 SupportSurface가 유효한가 |
| 현재 지지 발판 | `GroundState.SupportSurface`, 실제 접촉 후보 중 선택한 개별 Collider |
| 코요테 점프 가능 상태 | PlayerMotor의 `CoyoteJumpState`, 실제 접지 해제 후에도 잠시 가능 |
| 버퍼 입력 요청 | PlayerMotor의 `JumpInputState`, 아직 실행/만료되지 않은 누름 요청 |
| 근처 바닥 탐색 | `GroundState.Probe`, 현재 지지 발판이나 점프 자격을 뜻하지 않음 |

**현재 GroundState에서 IsGrounded=false이면 SupportSurface는 default이며 Collider=null이다.** 코요테 기회나 버퍼 요청을 위해 과거 발판을 현재 상태에 남기지 않는다. 점프 정책은 [PlayerMotor.md](PlayerMotor.md), 투영 원본 데이터는 [WorldProjection.md](WorldProjection.md)를 참고한다.

## 관련 클래스와 구조

아래 클래스는 `DimensionTraveler.Grounding`, 기존 `DimensionTraveler.Runtime` 어셈블리에 있다.

| 소스 | 책임 |
| --- | --- |
| [GroundDetector.cs](../Assets/_DimensionTraveler/Scripts/Physics/GroundDetector.cs) | 접촉 수명, 보조 탐색, 후보 구성, State 계산 및 이벤트 |
| [GroundState.cs](../Assets/_DimensionTraveler/Scripts/Physics/GroundState.cs) | 읽기 전용 `GroundState`와 `GroundProbeResult` |
| [GroundContactRules.cs](../Assets/_DimensionTraveler/Scripts/Physics/GroundContactRules.cs) | 법선/상승 속도/Collider 조건과 탐색값 정리 |
| [SupportSurface.cs](../Assets/_DimensionTraveler/Scripts/Physics/SupportSurface.cs) | 개별 지지 발판 관측값 |
| [SupportSurfaceIdentity.cs](../Assets/_DimensionTraveler/Scripts/Physics/SupportSurfaceIdentity.cs) | 논리 ID, ColliderKey, Describe 및 원본 메타데이터 |
| [SupportFootprint.cs](../Assets/_DimensionTraveler/Scripts/Physics/SupportFootprint.cs) | 발자국 샘플 구성과 Collider별 지지 수 계산, internal |
| [SupportSurfaceSelector.cs](../Assets/_DimensionTraveler/Scripts/Physics/SupportSurfaceSelector.cs) | 초기 순위 및 이전 발판 유지, internal |

Detector는 같은 객체의 Rigidbody를 요구한다. `Awake`에서 body와 자식 Collider 배열 `ownColliders`를 얻는다. `contacts` 사전 키는 `(Self Collider, Ground Collider)` 쌍이므로 복합 플레이어의 한 Collider Exit가 다른 Collider의 지지를 모두 지우지 않도록 한다.

`ContactSupport`는 두 물체의 접촉 기준점, 바닥 기준 법선과 마지막 갱신 단계 `Step`을 보관한다. `retainedSupportCollider`는 이전 완료 물리 단계의 선택 이력이다. `State`는 저장된 고정 필드가 아니라 매번 `CalculateState()`를 호출하는 읽기 전용 속성이다.

## GroundState와 스냅샷의 의미

| GroundState 속성 | 의미 |
| --- | --- |
| `SupportSurface` | 해당 관측 시 선택된 발판 |
| `IsGrounded` | `SupportSurface.IsValid`에서 계산 |
| `GroundNormal` | 접지 중 발판 법선, 아니면 Vector3.zero |
| `GroundCollider` | 접지 중 발판 Collider, 아니면 null |
| `IsContactBased` | 현재 구현에서는 IsGrounded와 동일 |
| `Probe` | 독립 보조 탐색 결과 |

`GroundProbeResult`는 `HasCandidate`, `Collider`, `Point`, `Normal`, `Distance`를 가진다. Distance는 SphereCast 이동 거리에서 시작 리프트를 빼고 0 이상으로 만든 진단값이다. 플레이어 Capsule과 발판 사이의 실제 분리 거리로 해석하면 안 된다.

GroundState와 SupportSurface는 readonly 값 스냅샷이다. 원본 접촉의 IsValid는 생성 시 Collider가 있었는지를 담는 기존 규약을 유지한다. 투영 접촉의 IsValid는 여기에 현재 원본/투영 매핑 유효성도 요구한다. 어느 경우든 스냅샷 자체가 플레이어의 현재 접촉을 감시하는 것은 아니므로 현재 접지는 새 `detector.State`를 읽는다. 투영 매핑이 무효가 되면 예전 투영 스냅샷의 SourceIdentity/SourceCollider는 null, 깊이 조회는 false가 된다. 캡처한 Id 문자열은 과거 값으로 남을 수 있다.

## 실제 충돌 기반 접지 조건

Task 016-B의 `HasCurrentSupportContact(Collider)`는 대표 SupportSurface와 독립적으로 특정 Collider의 현재 실제 지지 접촉을 조회한다. 기존 `contacts`, 상승 속도 조건 및 `IsCurrentSupport`를 그대로 사용하므로 법선, 분리 거리, 수명, geometry/mapping과 IgnoreCollision 조건도 동일하다. Probe나 13개 샘플 점수로 접촉을 만들지 않는다. 접촉 캐시를 추가하거나 후보 수집, 선택 이력, 이벤트, Probe와 물리 단계 시계를 변경하지 않는 읽기 전용 조회다. 실제 물리 단계가 완료된 뒤 사용하며, 전환에서 허용할 원본/투영 관계와 계획 범위는 DimensionPhysicsTransition이 별도로 검증한다.

Task 012-B부터 `Physics.ContactEvent`의 `UpdateContactBatch`가 같은 물리 단계의 실제 접촉 묶음을 먼저 갱신한다. `OnCollisionEnter`와 `OnCollisionStay`의 `UpdateContact` 경로도 유지한다. 두 경로 모두 같은 `RecordContact`를 사용해 접촉점마다 다음 조건을 검사한다.

- body의 유한한 Y 속도가 `MaximumGroundedUpwardSpeed=0.1m/s` 이하이다. 정확히 0.1은 허용한다.
- 자체 Collider는 이 body에 연결되고, enabled/activeInHierarchy이며 Trigger가 아니다.
- 상대 Collider는 존재하고 enabled/activeInHierarchy이며 Trigger가 아니고, groundLayerMask에 포함된다. 같은 body 및 플레이어 Transform 자식은 제외한다.
- 법선의 모든 성분이 유한하고 `normal.y >= MinimumUpwardNormal=0.65`이다. 벽/천장은 지지가 되지 않는다.

Task 012의 `IsGeometryCandidate`는 이 물리 조건을 완화하지 않고 지형 모드에 맞는 표현만 추가로 허용한다. 기본 `Original`에서는 생성된 ProjectionColliderLink를 가진 Collider를 제외한다. `Projected`에서는 설정한 생성기가 소유하고 활성 충돌과 유효한 단일 원본 매핑을 가진 투영 Collider만 허용한다. 같은 검사를 접촉 갱신, 캐시 재검증과 Probe 후보 필터에 사용한다.

Collider 쌍마다 갱신 콜백 안의 첫 유효 접촉 하나로 충분하다. 이는 발판 우선순위가 아니다. 같은 바닥 Collider를 여러 자체 Collider가 지지하면 법선 Y가 더 큰 관측을 쓰고, Y 동률은 X/Z 비교로 정리한다.

기록을 다시 사용할 때도 `IsCurrentSupport`가 Collider 상태, 현재 법선, 접촉 기준점의 현재 분리를 확인한다. 허용 분리는 두 Collider의 contactOffset 합 +0.001m이다. Rigidbody가 있는 Collider는 시각 보간 Transform보다 Rigidbody.position/rotation을 기준으로 접촉 기준점을 변환한다.

깨어 있는 접촉 기록은 단계 차이 1까지만 허용하며 갱신되지 않으면 만료한다. Sleep 중에는 Stay가 없을 수 있으므로 양측 body가 잠든 조건(상대가 정적이면 허용)과 기하 유효성을 만족하는 기록은 유지한다. 비활성화, 파괴, Trigger 변경과 접촉 기준점 이동은 Exit 콜백을 기다리지 않고 새 State 계산에서 걸러진다.

## SphereCast 보조 탐색

`UpdateProbe`는 현재 Scene의 PhysicsScene에서 아래 방향 SphereCast를 한다. 활성 자체 Collider들의 합친 월드 AABB로 시작점과 반지름을 계산한다.

- 반지름: `Min(bounds.extents.x, bounds.extents.z) * groundProbeRadiusScale`
- 시작점 Y: `bounds.min.y + radius + 0.04`
- 탐색 길이: `groundProbeDistance + 0.04`
- Trigger 무시, 동일 groundLayerMask와 지지 법선/상대 Collider 조건 적용

초기 겹침의 합성 법선을 피하려고 hit.distance<=0인 결과를 제외하고 가장 가까운 유효 결과를 보관한다. 히트 배열은 처음 16개이며 꽉 차면 2배로 늘려 다시 탐색한다. `groundProbeDistance=0`은 Probe만 끄며 실제 접지 판정은 유지한다.

Probe 후보가 있어도 실제 유효 접촉 후보가 없으면 `new GroundState(default, probe)`를 반환한다. 근처 하단 발판, 상승 중 탐색, 꼭대기에서 Y 속도가 0이 되는 상황만으로 접지나 코요테 기회를 복원하지 않는다.

## SupportSurface와 Identity

SupportSurface는 기존 관측값에 `IsProjected`, `SourceCollider`, `HasValidSourceMapping`, `TryGetSourceDepth`를 추가했다. `Collider`와 `Transform`은 항상 실제 접촉 표현을 가리킨다. 투영 접촉의 Id/SourceCollider/SourceIdentity/깊이는 ProjectionMapping의 원본 데이터이며 투영 X=0을 원본 깊이로 쓰지 않는다. HasValidSourceMapping은 투영 매핑의 상태이며 일반 원본 접촉에서는 false다. SupportRatio는 샘플 수가 0이면 0, 아니면 지지 수/전체 수다.

`SupportSurfaceIdentity.Describe`는 Collider와 **같은 GameObject**의 Identity를 읽는다. 명시 ID `surfaceId`를 Trim한 `SurfaceId`로 쓰며, 없으면 `hierarchy:` + ColliderKey를 사용한다. ColliderKey는 씬 경로(없으면 씬 이름), 조상 이름과 sibling index, 같은 객체의 Collider 컴포넌트 순서로 만든다. Instance ID와 콜백 관측 순서를 정렬 키로 쓰지 않는다.

같은 객체의 여러 Collider는 논리 ID가 같지만 ColliderKey와 샘플 점수는 각각 다르다. 부모 Identity는 자식 Collider에 자동 적용되지 않으며, 같은 ID의 Collider 점수를 합쳐 한 후보로 만들지도 않는다. ID가 중복되어도 접지는 유지하고 ColliderKey로 동률을 해결한다. 계층 변경에 따라 키가 달라질 수 있으므로 영구 원본 ID로 저장하지 않는다.

Task 010 확장에는 `SourceObject`, `GetSourceColliders`, `OwnsCollider`, `TryGetSourceDepth`, `IsProjectionSourceValid` 및 깊이 설정 필드가 있다. 현재 접지는 깊이 설정이 없어도 가능하다. 투영용 ID 유일성 정책은 접지보다 엄격하며 [WorldProjection.md](WorldProjection.md)에 정의한다.

## 후보 수집과 13개 샘플

```mermaid
flowchart TD
    A[실제 Collision Enter/Stay] --> B[Collider 쌍별 유효 접촉 기록]
    B --> C[CalculateState: 현재도 유효한 바닥 Collider만 수집]
    C --> D[플레이어 AABB의 발자국 샘플]
    D --> E[각 후보 Collider.Raycast로 지지 수 계산]
    E --> F[Describe: ID, 법선, 비율과 깊이 거리]
    F --> G[Select: 순위와 이전 발판 히스테리시스]
    G --> H[GroundState]
    I[SphereCast 보조 탐색] --> H
```

`SupportFootprint.BuildSamples`는 정규화 X/Z 격자를 단위 원 내부로 잘라 같은 가중치의 점을 만든다. 기본 해상도 5는 5×5 중 **13개 점**이다. 3/7/9 해상도는 각각 5/29/49개이며 설정을 3~9의 홀수로 정리한다.

격자를 22.5도 돌려 축 정렬 경계에서 한 행이 동시에 넘어가는 현상을 줄이고, AABB의 X/Z extents와 radiusScale로 배치한다. 레이는 바닥보다 `Max(extents.x, extents.z)*1.2 +0.04`만큼 높은 곳에서 아래로 내린다. 탐색 길이에는 이 리프트와 probe distance를 포함한다.

`CountSupportedSamples`는 **이미 실제 접촉이 확인된 후보 Collider 각각에** 직접 Raycast한다. Scene의 첫 히트가 겹친 다른 후보를 가리지 않으며 레이만 맞는 하단 발판을 새 후보로 추가하지 않는다. 각 히트에도 지지 법선 조건을 적용한다.

비율은 물리 접촉 면적이 아닌 발자국의 근사 점유도다. 실제 접촉이 있으면 샘플 0개도 유효한 후보다. 샘플 실패를 접지 상실로 바꾸지 않는다.

## 선택 순위와 15%포인트 히스테리시스

이전 발판이 없을 때의 `SupportSurfaceSelector.IsBetter` 순서는 다음과 같다.

1. SupportRatio가 큰 후보
2. `DepthDistance = Abs(collider.bounds.center.x - body.position.x)`가 작은 후보
3. Id의 Ordinal 오름차순
4. ColliderKey의 Ordinal 오름차순

DepthDistance는 **원본 Collider AABB 중심 기준 거리**다. 일반 접촉은 실제 Collider, 투영 접촉은 매핑된 원본 Collider의 중심 X를 사용한다. 명시적 기준점의 SourceDepth를 순위 계산에 새로 도입하지 않는다. 투영 ColliderKey도 원본 Collider의 기존 키를 사용해 생성된 표현 이름/생성 순서가 동률을 결정하지 않게 한다.

`Select`는 위 순위의 best를 구한 뒤, 이전 **동일 Collider 참조**가 아직 후보에 있으면 `best.SupportRatio - previous.SupportRatio <= supportSwitchHysteresis + 0.000001` 동안 이전 발판을 유지한다. 기본값 0.15는 상대 15% 증가가 아니라 **15%포인트** 우위다. 예를 들어 50%→65%는 유지하고, 50%→66%는 변경한다. 같은 비율에서 더 가까운 깊이나 더 작은 ID만으로 이전 발판을 빼앗지 않는다.

13개 기본 샘플에서 1개 우위는 약 7.69%포인트, 2개는 약 15.38%포인트다. 모든 Collider가 같은 샘플 집합의 전체 수를 사용한다. 이전 Collider가 제거/비활성화되거나 후보에서 사라지면 히스테리시스 대기를 적용하지 않고 남은 best로 바꾼다. 후보가 없으면 접지와 현재 SupportSurface를 함께 해제한다.

## 물리 콜백과 선택 이력 갱신

Detector의 `DefaultExecutionOrder(-100)` FixedUpdate는 `PreparePhysicsStep()`을 호출한다. Motor.Simulate도 동일 메서드를 사용한다. 자동 FixedUpdate 안의 같은 fixed time 호출은 중복 제거하지만, 물리 루프 밖의 수동 호출은 각각 새 준비로 취급한다.

1. 이전 완료 물리 관측으로 `CalculateState().GroundCollider`를 구해 retainedSupportCollider에 확정한다.
2. physicsStep을 증가시키고 만료/무효 접촉을 제거한다.
3. Probe와 접지 변화 통지를 갱신한다.
4. Motor가 점프를 실행하면 `InvalidateForJump()`가 contacts와 retainedSupportCollider를 즉시 지운다. Probe는 남을 수 있으나 접지를 만들지 않는다.
5. 실제 물리/Transform 동기화 후 ContactEvent의 UpdateContactBatch가 이 PhysicsScene과 body에 해당하는 모든 실제 Enter/Stay/Exit 쌍을 반영한 뒤 Probe와 접지 변화를 통지한다. native 버퍼를 보관하지 않고 점/법선/갱신 단계 값만 복사한다.
6. 그 뒤 개별 Enter/Stay도 같은 RecordContact로 갱신하고, Exit는 해당 바닥의 오래된 쌍만 제거한다. 묶음에서 이미 갱신된 새 발판/다른 자체 Collider의 기록은 보존한다. 그래서 Exit(A)→Stay(B) 순서 사이에 과거 B 접촉점의 수평 이동을 분리로 오인해 false 이벤트를 내지 않는다.
7. OnDisable은 ContactEvent 구독을 해제하고 접촉/이력/Probe를 지운다. OnEnable은 구독하고 body를 깨워 새 충돌 갱신을 받을 수 있게 한다. OnCollisionStay 메서드는 실제 접촉 보고 요청과 기존 메시지 경로를 위해 유지하며 providesContacts를 변경하지 않는다.

`State` 읽기는 선택 이력을 확정하지 않는다. Enter 콜백 중 첫 부분 상태를 읽었다고 그것이 다음 콜백의 영구 우선 발판이 되지 않는다. 착지 초기에 이력이 없으므로 best를 새로 고르고, 안정적으로 접지된 단계 이후에만 히스테리시스를 적용한다.

`GroundedChanged`는 실제 접지 bool이 바뀔 때만 통지한다. 접지 상태를 유지한 A→B 선택 변경 자체는 이 이벤트 대상이 아니다. State getter는 현재 기하 유효성을 계산하지만 그 읽기만으로 이벤트를 발생시키지는 않는다. 이벤트는 PreparePhysicsStep/충돌/무효화/비활성화의 통지 지점에서 발생한다.

## PlayerMotor 연결

Motor는 `GroundedChanged`에 구독하고 `ObserveGround`를 호출한다. 매 Simulate에서도 접지를 관측하므로 실제 접지와 코요테 기회를 별도로 갱신한다. 새 착지를 관측하면 점프 버퍼의 `NotifyLanding`을 호출한다.

접지 없이 점프 가능한 코요테 동안에는 State의 발판이 비어 있다. 착지 전 버퍼 입력도 발판을 만들지 않는다. 점프 실행 직후 새 물리 시뮬레이션 전이라도 State는 접지=false/발판=default여야 하며, 착지는 새 실제 접촉으로만 복원한다.

## Inspector와 프로젝트 설정

| 필드 | C# 기본값 | Bootstrap 직렬화 값 |
| --- | --- | --- |
| `groundProbeDistance` | 0.08m | 0.08 |
| `groundProbeRadiusScale` | 0.9 | 0.9 |
| `groundLayerMask` | Physics.DefaultRaycastLayers | m_Bits=4294967291(0xFFFFFFFB, Ignore Raycast 레이어 2 제외) |
| `supportSwitchHysteresis` | 0.15 | 0.15 |
| `supportSampleResolution` | 5 | 5 |
| `geometryMode` | `Original`(0) | 미직렬화, 기본 Original |
| `projectionGenerator` | null | 미직렬화, 기본 null |

법선 0.65와 상승 속도 0.1은 GroundContactRules 상수이며 Inspector 필드가 아니다. 탐색 거리 음수는 0, 비유한 값은 기본값으로 정리한다. 반지름 비율은 0.01~1, 비유한 값은 0.9다. 히스테리시스는 0~1, 비유한 값은 0.15다.

Bootstrap은 Trigger 아닌 3D CapsuleCollider와 3D 발판을 사용한다. 프로젝트 Fixed Timestep=0.02초, 중력=(0,-9.81,0), 자동 물리 모드는 FixedUpdate이고 `m_AutoSyncTransforms=0`이다. groundLayerMask가 곧 차원 전환의 충돌 설정인 것은 아니다. 개발용 씬의 ProjectionPlayground가 플레이어 Collider 필터와 GroundGeometryMode를 별도로 설정하며 전역 충돌 행렬은 바꾸지 않는다.

## 테스트 범위와 미검증 항목

아래 기존 fixture 개수는 Task 010 당시 [FullFinalResults.json](../Logs/Task010/FullFinalResults.json)의 기록이다. 당시 전체 325개가 통과했다. Task 012는 기존 369개 전체와 신규 투영 연동 테스트를 별도로 실행했으며 결과는 [WorldProjection.md](WorldProjection.md)의 Task 012 절에 기록했다.

| 구분 | fixture | 범위 |
| --- | --- | --- |
| EditMode | `GroundDetectorTests` 28 | 법선 0.65/속도 0.1 경계, Collider 제외 조건, Probe와 실제 접지 분리, 읽기 전용 관측 |
| EditMode | `SupportSurfaceSelectionTests` 27 | 15%포인트/동률, 순열, ID 누락/중복/복수 Collider, 샘플 개수/대칭/근사 |
| PlayMode | `GroundDetectorPhysicsTests` 25 | 실제 충돌, 벽/천장/Trigger, Probe 후보만 있는 공중, 실제 착지, Sleep/Exit/복합 자체 Collider, 제거/순간이동/마스크/경사 |
| PlayMode | `SupportSurfacePhysicsTests` 22 | 경계 정지/전환, 생성/콜백 순서, 좁은 발판과 하단 후보, 이전 발판 무효화와 점프 후 재선택 |
| PlayMode | `GroundSupportMotorIntegrationTests` 12 | 경계 점프/버퍼 착지, 만료 코요테 후 실제 하단 접촉, 모드 변경과 벽/Trigger 및 발판 제거 |

Task 010의 `ProjectionDataTests`는 같은 Identity와 투영 원본 조회의 호환성을 추가 확인한다. `WorldProjectionPhysicsTests`는 원본 물리와 Motor 유지 검증이며 실제 생성된 투영 Collider 접촉의 증거는 아니다.

독립 PhysicsScene 및 현재 기본 형상의 테스트다. 모든 PhysX 내부 콜백 순서, 복잡한 비정형/동적 이동 지형과 모든 플랫폼을 포괄하지 않는다. `GroundState.IsGrounded`와 `SupportSurface.IsValid`의 단순 비교는 같은 데이터의 일관성 검사이므로 실제 접촉의 독립 증거와 구분한다. Task 009 통합 테스트는 별도 접촉 관찰자도 사용한다.

## 현재 제약과 World Projection 연동

- 발자국은 자체 Collider의 합친 월드 AABB 근사다. 실제 접촉 면적, Collider별 정확한 발바닥 또는 일반 메시의 최적 지지 깊이를 구하지 않는다.
- `ownColliders`는 Awake에서 캐시되며 목록 자동 갱신이 없다. 이후 추가된 자체 Collider는 접촉 소유 조건을 통과할 수 있지만 Probe/샘플용 bounds 목록에 자동 편입되지 않는다. 이는 소스에서 확인한 제약이며 이번 작업에서 새 실패를 재현하거나 수정하지 않았다.
- 이동 발판 속도 전달, 경사면 전용 모터, 네트워크 결정성 및 범용 Physics Coordinator는 구현하지 않았다.
- 원본 접지의 ID 누락/중복 허용 규칙과 ProjectionMapping의 누락/중복 거부 규칙은 책임이 다른 의도된 차이다.
- Task 012에서는 ProjectionColliderLink를 통해 생성기의 현재 ProjectionMapping을 읽는다. 투영 객체에 원본 Identity나 ID를 복제하지 않는다.
- 단일 투영 표현에 여러 원본이 바인딩되면 접지 연결은 거부한다. 현재 생성기는 원본 Collider당 표현 하나이며, 서로 다른 표현이 겹치는 경우 기존 선택기를 그대로 쓴다. 다중 원본 하나의 표현에 대한 별도 선택 정책은 없다.
- 향후 원본/투영 충돌 표현을 교체할 때 contacts/retainedSupportCollider 및 Probe의 유효성, 물리 단계와 실제 재착지 순서를 관리해야 한다. 코요테 상태를 접지나 발판 잔존으로 구현하면 안 된다.

## Task 012의 지형 모드와 무효화

`ConfigureGeometry(GroundGeometryMode mode, WorldProjectionGenerator generator = null)`는 접지 해석의 개발용 설정 훅이다. contacts/이전 발판/Probe와 준비 시각을 지우고 body를 깨워 새 접촉을 받는다. 물리를 실행하거나 플레이어 위치를 바꾸지 않는다. 실제 차원 전환 API가 아니다.

Projected 모드의 접촉은 다음 경로로 해석한다.

```text
실제 Collision ContactPoint.otherCollider
→ ProjectionColliderLink.Owner
→ Owner.Mapping.TryGetProjectionSources(실제 Collider)
→ 단일 원본의 ProjectionSourceData 및 생성기 소유권/가용성 확인
→ 실제 Collider에 대한 기존 13개 샘플
→ 원본 ID/ColliderKey/깊이 거리의 SupportSurface
→ 기존 SupportSurfaceSelector
```

Link는 생성기의 최신 Mapping을 읽으므로 Refresh로 Mapping 인스턴스가 교체되어도 과거 레지스트리를 사용하지 않는다. 원본/투영 비활성화와 파괴, ID 누락/중복, 매핑 해제와 생성기 정리는 Exit 없이도 새 State에서 제외한다. 생성기도 다음 준비 단계에 무효 객체를 제거한다.

완전 중첩에서는 실제 접촉한 Collider만 후보다. 샘플은 접촉 후보를 추가하지 않으며 모든 겹친 Collider의 동일 접촉점을 보장하지 않는다. 현재 환경에서 생성 순서를 바꾼 테스트는 양쪽 실제 접촉, 동률 A 선택 및 선택 표현 제거 후 B 재평가를 확인했다. 다른 PhysX/플랫폼의 접촉 다양성은 보장하지 않는다.

## Task 012-B의 접촉 보정과 책임 경계

동높이 투영 Box의 내부 모서리 충돌로 실제 상승과 접지 해제가 발생한 결함은 GroundDetector 조건을 바꾸지 않고 물리 접촉 법선 단계에서 개선했다. ProjectionContactFilter는 등록된 플레이어/생성기의 기하학적으로 확정된 내부 상단 모서리만 처리한다. 정상 벽/단차/외곽과 점프/낙하는 기존 판정을 따른다. 이 컴포넌트가 GroundState, 접촉 캐시 또는 발판 선택 결과를 직접 작성하지 않는다.

현재 문서의 속도/법선 기준, IsCurrentSupport의 분리/수명 검사, 실제 접촉 후보, 13개 샘플과 15%포인트 히스테리시스는 그대로다. 보정된 실제 접촉은 UpdateContactBatch/UpdateContact의 공유 RecordContact로 들어오며 매핑과 원본 정보 조회도 같다. 물리적인 들뜸을 없앤 뒤 추가로 발견한 콜백 중간 false 알림은 실제 접촉 묶음의 선갱신으로 해결했다. 과거 State를 강제로 유지하거나 이벤트를 숨긴 것이 아니다. 상세 A/B 실험, 수명/스레드 규칙과 검증 결과는 [WorldProjection.md](WorldProjection.md)의 Task 012-B 절을 참고한다.

## Task 013 통합 검증

2026-12-18에 기존 466개와 신규 통합 PlayMode 11개를 포함한 전체 **477/477**을 실제 재실행했다. 이번 작업에서는 GroundDetector/SupportSurface/선택기나 기존 테스트를 수정하지 않았다. 신규 테스트는 6개 발판의 왕복/경계 점프, 동일 Identity의 다중 Collider, 3중 완전 중첩의 실제 후보와 제거 후 재선택, 원본/투영 개발 설정 반복, 시간 간격별 재생성 및 10/50/100개 반복 수명을 확장 검증한다.

독립 충돌 관찰자와 실제 접촉 후보를 대조했으며, 평면 경계에서는 접지와 유효 원본 매핑이 유지되고 실제 구멍/점프 직후/Clear에서는 접지와 현재 발판이 함께 해제됐다. 3중 중첩은 두 등록 순서 모두 A→B→C 원본 제거에 따라 재선택한 뒤 마지막 제거에서 공중이 됐다. 샘플 13개/히스테리시스 0.15와 기존 선택 순위는 유지한다. 이는 현재 PhysX 환경의 관측이며 모든 중첩 형상의 접촉을 보장하지 않는다.

실제 Prototype_Projection2D의 Domain Reload/Scene Reload 네 조합, 총 8회 Play에서는 자동 입력 왕복 중 None/잘못된 접지 해제 이벤트가 0이었다. 종료 후 GroundDetector의 프로젝트 ContactEvent 구독과 생성기의 두 접촉 보정 구독은 각각 0으로 복귀했다. 사람의 직접 조작/다른 플랫폼 검증은 수행하지 않았다. 구체적인 호출 경계, 측정 조건, 결과 파일과 향후 Dimension Controller 정책은 [WorldProjection.md의 Task 013 절](WorldProjection.md#task-013--최종-통합-검증)에 모았다.
