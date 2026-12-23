# PlayerMotor — 이동과 점프

Task 017은 기존 Motor 수치를 유지하면서 개발 씬의 이동 기준을 Cinemachine 출력과 분리된 안정적인 목표 방향으로 연결했다. `InputReader`는 기존 Player/Look 액션도 독립 복제해 읽고, `DimensionCameraCoordinator`가 3D 회전과 이동 기준을 조정한다. 수평 속도 재해석은 실제 물리 성공 커밋에서 한 번 적용한다. [DimensionController.md의 Task 017 절](DimensionController.md#task-017--cinemachine-카메라와-이동-연동)에 정책과 검증을 정리했다. 아래 Task 010까지의 문서와 검증 수치는 당시 이력이다.

Task 002~006의 구현과 Task 007~010 이후의 현재 연결을 설명한다. 기준은 Unity 6000.7.0f1의 C# 소스와 `Prototype_Bootstrap` 직렬화 설정이다. 문서화 작업에서는 Unity 실행, 테스트 재실행 및 코드 변경을 하지 않았다.

## 목적과 책임

`PlayerMotor`는 입력을 물리 단계에서 이동 방향과 Rigidbody 속도로 변환하고, 실제 접지 관측을 바탕으로 점프 요청을 소비한다. 수평 속도는 직접 갱신하며 중력과 충돌 해결은 Unity 3D 물리에 맡긴다.

| 상태 | 소유자 | 의미 |
| --- | --- | --- |
| 실제 접지 | `GroundDetector.State` | 현재 유효한 충돌 접촉 및 선택된 지지 발판 |
| 현재 지지 발판 | `GroundState.SupportSurface` | 접지 판단에 쓰인 개별 Collider의 관측값 |
| 코요테 점프 기회 | Motor의 `CoyoteJumpState jumpOpportunity` | 접지가 없어도 잠시 남을 수 있는 일회성 점프 자격 |
| 점프 요청 | Motor의 `JumpInputState jumpInput` | 입력 시각, 만료 시간과 해제 여부를 가진 대기 요청 |

`PlayerMotor.IsGrounded`는 GroundDetector에 위임한다. 코요테 기회가 남았다는 이유로 접지를 true로 만들지 않는다. 실제 접지와 발판 선택의 자세한 규칙은 [GroundDetector.md](GroundDetector.md)에 있다.

## 관련 클래스와 파일

모든 Runtime 클래스는 기존 `DimensionTraveler.Runtime`에 속한다.

| 소스 | 책임 |
| --- | --- |
| [PlayerMotor.cs](../Assets/_DimensionTraveler/Scripts/Player/PlayerMotor.cs) | 입력 전달, 물리 단계 순서, 실제 접지/점프 연결, Rigidbody 속도 및 X 제약 |
| [PlayerMotorMath.cs](../Assets/_DimensionTraveler/Scripts/Player/PlayerMotorMath.cs) | `PlayerMovementMode`, `CalculateDirection`, `CalculateVelocity`, `SanitizeRate` |
| [PlayerJumpMath.cs](../Assets/_DimensionTraveler/Scripts/Player/PlayerJumpMath.cs) | 높이 검증, `CalculateInitialSpeed`, `StartJump`, `CutJump` |
| [CoyoteJumpState.cs](../Assets/_DimensionTraveler/Scripts/Player/CoyoteJumpState.cs) | `ObserveGround`, `CanJump`, `Consume`, `Reset` |
| [InputReader.cs](../Assets/_DimensionTraveler/Scripts/Input/InputReader.cs) | Input System 액션 수명, 이동값과 점프 입력 경계 수집 |
| [JumpInputState.cs](../Assets/_DimensionTraveler/Scripts/Input/JumpInputState.cs) | `JumpInput` 값, 입력 경계 및 시간 제한 요청 상태 |

네임스페이스는 이동/점프가 `DimensionTraveler.Player`, 입력이 `DimensionTraveler.Input`, 접지가 `DimensionTraveler.Grounding`이다. `PlayerMotor`는 같은 GameObject의 Rigidbody와 GroundDetector를 요구한다.

## InputReader 연결과 입력 수명

Bootstrap의 `Temporary Player`에는 `InputReader`, `PlayerMotor`, `GroundDetector`, Rigidbody 및 Y 방향 CapsuleCollider가 있다. Motor의 `inputReader`는 같은 객체의 Reader, `movementCamera`는 `Main Camera` Transform이다.

Reader는 [InputSystem_Actions.inputactions](../Assets/InputSystem_Actions.inputactions)의 `Player/Move`와 `Player/Jump`를 `Awake`에서 찾아 **액션별 Clone**을 소유한다. 공유 InputActionAsset 전체를 Enable/Disable하지 않는다. `inputActions`가 null이면 오류를 기록하고 Reader를 비활성화한다. 경로가 누락된 액션은 `FindAction(..., true)`의 오류 경로이며 자동 대체가 없다.

- `Player/Move`: Value/Vector2. WASD, 방향키, Gamepad leftStick 바인딩이 있다. Joystick/XR 바인딩도 자산에 있으나 해당 장치 동작은 기존 자동화 검증 범위가 아니다.
- `Player/Jump`: Button. Space, Gamepad buttonSouth 및 XR secondaryButton이 있다. Reader는 `performed`를 누름, `canceled`를 해제로 받는다.
- `OnEnable`에서 복제 액션을 켠다. `OnDisable`에서 끄고 이동값과 점프 상태를 초기화한다. `OnDestroy`에서 구독을 해제하고 복제 액션을 Dispose한다.

Reader와 Motor는 **서로 다른 JumpInputState 인스턴스**를 가진다. Reader 쪽은 누름/해제 경계를 보존하고 `ConsumeJumpInput()`으로 전달한다. 소비해도 Held 상태는 남는다. Motor 쪽은 `Submit`으로 받은 요청을 실제 게임 시간 기준으로 만료/소비한다. 하나의 물리 단계 사이에 눌렀다 놓아도 두 경계와 최종 Held 상태를 함께 전달할 수 있다.

`SetMoveInput`은 Reader가 없을 때 FixedUpdate가 읽는 외부 이동 입력이다. `SetJumpInput`은 이전 Held와 비교해 경계를 만들고, `SubmitJumpInput`은 명시적인 `JumpInput`을 받는다. 점프 입력 시각이 유효하면 그대로 사용하고 없으면 Motor의 현재 `simulationTime`을 사용한다. Reader가 연결되어 있을 때는 Motor.Update의 Reader 전달 경로와 외부 점프 제출을 중복 사용하지 않아야 한다.

## Update와 물리 단계의 데이터 흐름

```mermaid
flowchart TD
    A[Input System 점프 콜백] --> B[Reader: 입력 경계와 누름 시각 보존]
    C[InputReader.Update: MoveInput] --> F[PlayerMotor.FixedUpdate]
    B --> D[PlayerMotor.Update: ConsumeJumpInput과 SubmitJumpInput]
    D --> E[Motor: 대기 점프 요청]
    E --> F
    F --> G[Simulate: PreparePhysicsStep]
    G --> H[시간, X 제약과 이동 방향 계산]
    H --> I[ApplyJump: 실제 접지와 코요테 및 요청 확인]
    I --> J[CalculateVelocity: 현재 실제 접지에 따른 수평 속도]
    J --> K[Rigidbody.linearVelocity 기록]
    K --> L[Unity 3D 물리 시뮬레이션]
    L --> M[충돌 콜백: GroundDetector 갱신과 착지 통지]
```

InputReader.Update와 Motor.Update 사이에 별도 실행 순서 속성은 없다. 이동은 가장 최근 Reader.MoveInput, 점프는 콜백에서 보존한 경계를 전달한다. 렌더 프레임마다 FixedUpdate가 반드시 하나씩 실행되는 구조로 가정하지 않는다.

`GroundDetector`에는 `DefaultExecutionOrder(-100)`이 있어 자동 FixedUpdate에서 먼저 준비한다. Motor의 `Simulate`도 `PreparePhysicsStep()`을 호출하지만, 자동 물리 단계 안에서는 동일 `Time.fixedTimeAsDouble` 준비가 중복되지 않는다.

Motor.FixedUpdate는 `Simulate(input, Time.fixedDeltaTime, Time.fixedTimeAsDouble)`을 호출한다. 이 메서드는 다음 순서로 처리한다.

1. 접지의 이전 완료 물리 단계 관측을 준비한다.
2. `simulationTime = Math.Max(simulationTime, gameplayTime)`으로 게임 시간을 갱신한다.
3. 모드별 X 제약 및 이동 방향을 결정하고 현재 `body.linearVelocity`를 읽는다. 2D에서는 로컬 속도의 X를 0으로 만든다.
4. `ApplyJump`에서 실제 접지 관측, 요청과 자격 검사, 발사/컷 및 요청 수명을 처리한다.
5. 점프 무효화까지 반영된 **현재 IsGrounded**로 지상/공중 수평 가감속을 고른 뒤 속도를 한 번 기록한다.

공개 오버로드 `Simulate(input, deltaTime)`은 내부 시간을 음수가 아닌 deltaTime만큼 전진시킨다. 어느 오버로드도 Physics.Simulate를 실행하지 않는다. 수동 실행은 자동 Motor.FixedUpdate를 대신하는 물리 단계에서만 사용해야 하며, 테스트에서는 Motor를 비활성화한 뒤 수동 호출한다.

## 2D/3D 방향과 깊이 제약

| 모드 | `CalculateDirection` | Motor 처리 |
| --- | --- | --- |
| `TwoD` | `input.x`를 -1~1로 Clamp해 월드 +Z에 곱한다. `input.y`는 Clamp 전에 무시한다 | `FreezePositionX` 설정, 속도 X=0 |
| `ThreeD` | 카메라 right/forward를 수평 X/Z 평면에 투영하고 정규화해 Vector2 입력과 조합한다 | `FreezePositionX` 해제, X/Z 이동 허용 |

3D 입력과 최종 방향 크기는 각각 1 이하로 제한한다. 카메라가 수직을 바라봐 수평 forward 또는 right가 퇴화하면 외적으로 대체 축을 만든다. 아날로그 입력 크기는 1 미만일 때 유지한다. Motor에 3D 카메라 참조가 없으면 방향을 0으로 하여 감속한다. 카메라 이동이나 회전 자체는 Motor가 제어하지 않는다.

2D 진입 시 **현재 물리 X 위치를 고정**한다. X=0으로 이동시키지 않으며 원본 발판 깊이도 읽지 않는다. `MovementMode` setter는 모드 값만 기록하고, 실제 제약은 OnEnable 및 다음 Simulate에서 적용한다. 기존 회전/다른 위치 제약은 보존하고 OnDisable에서 활성화 전 X 고정 비트로 되돌린다. 투영 평면 X=0 규약은 [WorldProjection.md](WorldProjection.md)의 별도 설계다.

## Rigidbody 수평 속도와 가감속

`PlayerMotorMath.CalculateVelocity`는 현재 `(velocity.x, 0, velocity.z)`에서 `direction * maximumMoveSpeed`를 향해 `Vector3.MoveTowards`를 적용한다. 입력 방향이 0이 아니면 가속률, 0이면 감속률을 사용한다. 반대 방향 입력도 가속률을 사용하며 속도 벡터가 0을 지나 반대쪽으로 바뀐다.

지상은 35/45m/s², 공중은 28/32m/s²를 사용하며, **최대 수평 속도는 둘 다 6m/s**다. 계산 결과를 최대 속도 이하로 Clamp하므로 외부 충격의 초과 수평 속도도 다음 Motor 단계에서 잘릴 수 있다. NaN/Infinity/음수 가감속률은 상태 선택 오버로드에서 0으로 정리한다.

수평 갱신은 전달받은 Y 속도를 그대로 반환한다. 점프 수식은 X/Z를 유지하고 Y만 바꾼다. 이후 Unity 물리 단계가 중력, 마찰과 접촉 충격을 적용하므로 시뮬레이션 후 실제 수평 속도가 Motor 목표값과 같다고 보장하지 않는다.

점프 실행은 `InvalidateForJump()`로 접지를 먼저 해제한다. 따라서 발사 단계부터 공중 가감속을 쓴다. 착지 콜백이 아직 확인되지 않은 단계도 공중 가감속을 유지하고 실제 접지가 확인된 다음 Motor 단계에서 지상률로 복귀한다.

## 가변 높이 점프

`ApplyJump`는 유효 요청과 점프 자격이 모두 있고, `body.useGravity=true`이며 초기 속도가 양수일 때만 요청을 소비한다. 정상 점프는 실제 접지를 우선 사용하고 실제 접지가 없을 때 코요테 기회를 검사한다.

`PlayerJumpMath.CalculateInitialSpeed(height, gravityY)`는 음의 월드 Y 중력에 대해 `sqrt(2 * -gravityY * height)`를 계산한다. 기본 최대 높이 2.2m, 중력 Y=-9.81에서 초기 속도는 약 6.56993m/s다. `StartJump`는 기존 Y를 이 값으로 교체하므로 낙하 중 코요테 점프도 동일 발사 속도로 시작한다.

발사 시 `jumpOpportunity.Consume()`으로 기회를 소모하고 `groundContact.InvalidateForJump()`로 현재 발판과 접지 기록을 즉시 지운다. 공중에서 반복 누르거나 버튼을 계속 누르는 것만으로 기회가 재생성되지 않는다.

해제 입력은 `jumpCutRequested`로 다음 물리 단계까지 보존한다. 점프 상승 중 `CutJump`는 Y 속도를 `sqrt(2 * -gravityY * minimumJumpHeight)` 이하로 제한하며, 이미 더 느리거나 하강 중이면 속도를 더하지 않는다. 기본 최소 높이 0.9m는 **해제 시 남은 상승 속도 상한을 정하는 수식 값**이다. 해제 전 이미 오른 높이, 이산 물리 적분과 충돌 때문에 모든 점프의 실제 최고점이 정확히 0.9/2.2m인 것은 아니다.

요청이 대기 중 해제된 사실도 `requestReleased`로 남는다. 착지 버퍼의 짧은 탭은 실행 단계에서 발사와 컷을 함께 적용한다. 높이 설정은 유한한 음수 아닌 최대 높이와 0~최대 사이 최소 높이로 정리하며, 유효하지 않은 높이/중력 또는 중력 Y>=0에서는 발사하지 않는다.

## 코요테 타임

`CoyoteJumpState`는 실제 접지를 처음 관측하거나 다시 착지하면 기회를 부여한다. 지지 상실을 관측할 때 기회가 있고 상승 상태가 아니어야 `leftGroundAt`을 기록한다. Motor는 Y 속도 >0.1m/s를 상승으로 전달한다. 정상 점프 및 위로 발사된 이탈은 새 유예 기회를 주지 않는다.

`CanJump`는 실제 접지 중이면 남은 기회를 허용하고, 공중에서는 이탈 후 기본 0.10초 이내만 허용한다. 마감 시각은 포함하며 double 차감 오차용 1e-9초 허용치가 있다. 만료 또는 소비한 기회는 이후 시간 설정을 늘리거나 공중 관측을 반복해도 복구되지 않는다. 0/잘못된 시간 설정은 공중 유예만 끄며 정상 지상 점프는 가능하다.

유예 중 `IsGrounded=false`, 현재 SupportSurface는 비어 있고 공중 가감속을 사용한다.

## 점프 버퍼

Motor의 `JumpInputState.Submit`은 최신 누름 요청 하나를 저장한다. 입력 수집 시의 `PressedAt`을 보존하므로 Update에서 전달받는 시각부터 버퍼 시간을 다시 시작하지 않는다. 기본 요청 유효 시간은 0.10초이며 마감은 1e-9초 오차 범위에서 포함한다.

실제 착지를 `CoyoteJumpState.ObserveGround`가 새로 관측하면 Motor는 `jumpInput.NotifyLanding`을 호출한다. 요청이 **착지 관측 시점에** 유효했으면 `landingDelivery`로 다음 물리 단계에 한 번 전달할 수 있다. 착지가 마감 이후면 복구하지 않는다. `CompletePhysicsStep`이 전달 유예를 끝내므로 추가 단계까지 무기한 연장되지 않는다.

버퍼 0/음수/NaN/Infinity는 게임플레이 버퍼를 끈다. 다만 입력을 첫 물리 단계에 전달하는 `awaitingFirstPhysicsStep`은 유지해 Update와 FixedUpdate 사이의 정상 지상 탭을 잃지 않는다. 이는 착지 전 요청을 장기간 보관하는 기능과 다르다. 요청은 한 번 소비하며, 유지 입력만으로 다음 착지에서 재점프하지 않는다.

시간은 `Time.timeAsDouble`/`Time.fixedTimeAsDouble` 계열의 scaled gameplay time이다. 외부 스케줄러도 같은 시간 축을 써야 한다.

## Inspector 기본값과 현재 Bootstrap 설정

| 필드 | C# 기본값 | Bootstrap 직렬화 값 |
| --- | --- | --- |
| `inputReader` | null | 같은 플레이어의 InputReader |
| `testMovementMode` | `TwoD` | 0 = `TwoD` |
| `movementCamera` | null | Main Camera Transform |
| `maximumMoveSpeed` | 6m/s | 6 |
| `groundAcceleration` / `groundDeceleration` | 35 / 45m/s² | 35 / 45 |
| `airAcceleration` / `airDeceleration` | 28 / 32m/s² | 28 / 32 |
| `maximumJumpHeight` / `minimumJumpHeight` | 2.2 / 0.9m | 2.2 / 0.9 |
| `coyoteTime` / `jumpBufferTime` | 0.1 / 0.1초 | 0.1 / 0.1 |
| InputReader.`inputActions` | null | Assets/InputSystem_Actions.inputactions |

씬 Rigidbody는 질량 1, useGravity=true, Interpolate=None, Collision Detection=Discrete, Constraints=112(회전 X/Y/Z 고정)다. X 고정은 Motor가 2D 실행 시 추가한다. CapsuleCollider는 반지름 0.5, 높이 2, Direction=Y, Trigger=false다. 프로젝트 중력은 (0, -9.81, 0), Fixed Timestep은 0.02초, Time Scale은 1이다. Input System 처리 방식은 프로젝트의 `activeInputHandler=1`이다. 별도 InputSettings 에셋의 Update Mode를 이 문서에서 확인된 직렬화 값으로 단정하지 않는다.

## 테스트 범위와 증거

이번 문서 작업에서는 테스트를 재실행하지 않았다. 아래 개수와 통과 결과는 **Task 010 당시 저장된** [FullFinalResults.json](../Logs/Task010/FullFinalResults.json)의 기록이다. 전체 325개 중 EditMode 193개와 PlayMode 132개가 통과했다. Logs는 Git 제외 경로이므로 다른 체크아웃에 없을 수 있다.

| 구분 | 관련 fixture | 확인하는 범위 |
| --- | --- | --- |
| EditMode | `PlayerMotorMathTests` 21, `PlayerAirMovementMathTests` 21 | 2D/카메라 방향, 대각선/아날로그, 수평 속도 및 Y 보존, 가감속 선택과 초과 속도 제한 |
| EditMode | `PlayerJumpMathTests` 20, `CoyoteJumpStateTests` 18, `JumpInputStateTests` 24 | 점프 수식과 컷, 유예/버퍼 마감 및 소비, 시간 전달, 탭/해제 보존, 0 설정 |
| EditMode | `PlayerMotorSceneTests` 1 | Bootstrap 입력/카메라/접지 컴포넌트 연결과 Fixed Timestep |
| PlayMode | `PlayerMotorPhysicsTests` 8, `PlayerAirMovementPhysicsTests` 11 | 실제 X/Z 이동과 깊이 고정, 외력/모드 변경, 공중 제어, 미확인 접지 시 공중률 |
| PlayMode | `InputReaderTests` 3, `JumpInputIntegrationTests` 5 | 가상 키보드/게임패드 입력, 자동 Update/FixedUpdate 경로, 같은 입력 갱신의 탭, 착지 버퍼 |
| PlayMode | `PlayerJumpPhysicsTests` 9, `JumpAssistPhysicsTests` 26 | 실제 점프/높이 비교, 유예와 버퍼 경계, 재점프 방지, 시간 간격 변화 |
| PlayMode | `PlayerMotorIntegrationTests` 4, `GroundSupportMotorIntegrationTests` 12 | 이동 중 점프와 방향 반전, 실제 착지, 경계 발판 재선택 및 복합 접촉 |

Task 010의 `WorldProjectionPhysicsTests` 중 두 모드 조건은 원본 깊이를 3으로 설정해도 Motor가 플레이어 X=0을 유지하고 정상 이동/점프하는 독립 검증이다. 접지 fixture와 겹치는 검증은 기능별 증거이며 개수를 더해 별도 전체 통과 수로 해석하지 않는다.

자동화는 주로 독립 PhysicsScene의 수동 단계와 가상 입력을 사용한다. 실제 하드웨어, 모든 플랫폼/프레임 조합, 비정형 이동 발판과 투영 Collider 상의 이동은 검증하지 않았다. 일부 접촉 마감 테스트는 현재 PhysX의 이산 단계 결과에 의존한다.

## 현재 제약과 향후 연동

- 임시 `testMovementMode`와 공개 `MovementMode`만 있다. Dimension Controller, 차원 전환 연출, 플레이어 원본 깊이 정렬과 복구는 구현하지 않았다.
- 2D 고정 X와 World Projection의 X=0은 현재 자동 연결되지 않는다. 향후 전환 담당자가 이동/정렬/물리 활성화 순서와 접지 무효화 시점을 정해야 한다.
- `Simulate`를 Physics Coordinator가 사용하려면 자동 FixedUpdate와 중복 실행을 막고, 준비 → Motor 계산 → 실제 물리 → 콜백 순서를 유지해야 한다. 현재 Coordinator 구현은 없다.
- 충돌/마찰은 Unity 물리가 처리한다. Motor가 지형 속도를 더하는 이동 발판 동승, 경사면 전용 이동, 사용자 정의 중력, 벽 점프나 다중 점프는 없다.
- 공개 수동 API는 유효한 입력과 같은 시간 축의 호출을 전제로 한다. 모든 비정상 Vector/시간/속도 값에 대한 범용 검증 계층은 없다.
- 씬 기본값과 수식 계약을 대조했으며 이번 문서 작업에서 새 런타임 결함을 재현한 것은 아니다. 향후 투영 접촉의 원본 조회와 수명 관리는 [WorldProjection.md](WorldProjection.md)에 정리했다.

## Task 017 이동 기준과 속도 연결

Motor의 실제 방향 계산은 기존 `PlayerMotorMath.CalculateDirection`을 그대로 사용한다. 2D는 input.x를 월드 Z로 변환하며 카메라 회전과 input.y를 무시한다. 3D는 `MovementCamera`의 수평 right/forward를 사용한다. 개발 씬에서 이 참조는 Main Camera가 아니라 Coordinator의 `Stable Movement Reference`다. 이 Transform은 3D 목표 yaw만 반영하고 Cinemachine Blend에는 회전하지 않는다. 자유 회전 입력을 받으면 의도된 yaw 변경만 반영한다.

`MaximumMoveSpeed` 읽기 전용 속성을 추가해 전환 정책이 실제 Motor의 속도 상한을 사용하게 했다. 기본 최대 속도 6, 지상 가속/감속 35/45, 공중 28/32, 점프 높이와 코요테/버퍼 수치는 변경하지 않았다. 새 입력을 우선해 기존 관성을 즉시 반전하지 않으며 반대 입력도 Motor의 기존 가속 규칙을 따른다.

`DimensionTransitionVelocity`는 3D 수평 속력을 출발 카메라의 화면 수평 진행 부호에 따라 ±Z로 재배치한다. 내적의 절댓값이 0.001m/s 이하로 모호하면 0으로 하고 임의의 좌우 방향을 만들지 않는다. 2D→3D에서는 기존 부호 있는 Z 속도를 목표 3D 카메라의 수평 right로 옮긴다. 수평 속도는 기존 상한 이내이며 반복 전환으로 속력을 늘리지 않는다. 입력 유무를 속도의 생성 근거로 삼지 않는다.

물리 적용 경계에서 원래 수평 속도로 변환값을 계산해 두고, 실제 새 접촉과 Task 016-B 검증을 통과한 `TryCommit` 경계에서 적용한다. 접촉 확인 전에는 기존 Task 016의 축 정책을 유지한다. 특히 2D→3D의 새 X 속도로 검증 깊이에서 먼저 이동하는 일을 피한다. 커밋 시 Y는 그때의 실제 중력/접촉 해결 결과를 유지하고 각속도는 건드리지 않는다. 실패/취소 시 미적용 변환값을 버리고 기존 Placement 스냅샷으로 복구한다.

카메라/속도 정책은 선택적 연결이다. Coordinator가 없는 기존 씬과 독립 물리 fixture는 기존 Task 016 축 정책을 유지한다. Coordinator가 비활성화되면 소유하던 Motor 참조를 복원하고 새 속도 정책을 적용하지 않는다. 이동과 점프를 새로 구현하거나 Main Camera Blend에 Rigidbody 방향을 종속시키지 않는다.
