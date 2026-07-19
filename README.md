# Patima Reward Server

Microsoft Orleans의 기본 개념과 다중 Silo 환경의 동작을 직접 확인하기 위해 만든 학습용 일일 보상 서버입니다.

이 프로젝트는 단순히 Orleans API를 호출하는 예제를 만드는 데 그치지 않고, Grain 기반 비즈니스 로직, PostgreSQL 영속화, 다중 Silo 클러스터링, 장애 감지와 복구를 직접 구성하고 검증하는 것을 목표로 했습니다.

---

## 1. 왜 만들게 되었는가?

게임 서버에서는 하나의 플레이어에게 동시에 여러 요청이 들어오거나, 서버 인스턴스 일부가 종료되는 상황이 발생할 수 있습니다.

직접 분산 서버를 구성한다면 다음 문제를 처리해야 합니다.

- 특정 플레이어의 상태가 어느 서버에 있는지 확인
- 같은 플레이어에 대한 동시 요청 충돌 방지
- 서버 장애 감지
- 장애가 발생한 서버의 작업을 다른 서버로 이동
- 서버 재시작 후 기존 상태 복구
- 여러 서버가 동일한 클러스터에 참여하도록 관리

Microsoft Orleans는 이러한 분산 실행 기반을 제공하고, 개발자가 Grain 내부의 비즈니스 로직과 상태 관리에 집중할 수 있도록 도와줍니다.

본 프로젝트에서는 플레이어별 일일 보상 기능을 예제로 사용해 다음 핵심 개념을 직접 확인했습니다.

- Virtual Actor와 Grain
- Silo와 Cluster
- Grain Persistence
- ADO.NET Clustering
- Membership 상태 변화
- Silo 장애 후 Grain 재활성화

---

## 2. 무엇을 이용하였는가?

### 기술 스택

- .NET / C#
- ASP.NET Core Minimal API
- Microsoft Orleans
- Orleans ADO.NET Persistence
- Orleans ADO.NET Clustering
- PostgreSQL 17
- Npgsql
- Docker
- Docker Compose(물리적으로 2개의 서버를 사용할 수 없어 container 를 사용해 2개인 것처럼 구성)

### 주요 NuGet 패키지

- `Microsoft.Orleans.Server`
- `Microsoft.Orleans.Persistence.AdoNet`
- `Microsoft.Orleans.Clustering.AdoNet`
- `Npgsql`
- `Microsoft.AspNetCore.OpenApi`

### 주요 구성 요소

| 구성 요소 | 역할 |
|---|---|
| ASP.NET Core | HTTP API 제공 |
| PlayerGrain | 플레이어별 상태와 일일 보상 로직 처리 |
| Orleans Silo | Grain 실행, 활성화, 라우팅 및 클러스터 참여 |
| PostgreSQL | Grain 상태와 Orleans Membership 정보 저장 |
| Docker Compose | PostgreSQL 1개와 Silo 2개 실행 |
| Named Volume | PostgreSQL 데이터를 컨테이너 생명주기와 분리해 유지 |

---

## 3. 어떻게 동작하는가?

### 전체 구조

```text
Client
  ├─ HTTP localhost:5001
  │      └─ patima-silo-1
  │
  └─ HTTP localhost:5002
         └─ patima-silo-2

patima-silo-1 ─┐
               ├─ patima-postgres:5432
patima-silo-2 ─┘
```

Docker Compose는 다음 컨테이너를 실행합니다.

```text
patima-postgres
patima-silo-1
patima-silo-2
```

두 Silo는 동일한 애플리케이션 이미지와 Orleans 설정을 사용합니다.

- 같은 `ClusterId`
- 같은 `ServiceId`
- 같은 PostgreSQL
- 같은 Grain 코드
- 같은 Grain Storage Provider

각 컨테이너 내부에서는 동일한 Orleans 포트를 사용할 수 있습니다.

```text
HTTP      8080
Silo      11111
Gateway   30000
```

호스트에 공개되는 HTTP 포트만 다르게 매핑합니다.

```text
localhost:5001 → silo1:8080
localhost:5002 → silo2:8080
```

### Grain 동작

플레이어 ID를 Grain Key로 사용합니다.

```csharp
var player = grainFactory.GetGrain<IPlayerGrain>("player-100");
```

논리적으로 다음 Grain을 가리킵니다.

```text
PlayerGrain("player-100")
```

호출이 어느 HTTP API로 들어왔는지와 관계없이 같은 Orleans Cluster에서는 동일한 논리 Grain을 호출합니다.

```text
localhost:5001 → PlayerGrain("player-100")
localhost:5002 → PlayerGrain("player-100")
```

Orleans는 Grain이 어느 Silo에 활성화되어 있는지 확인하고 요청을 해당 Silo로 라우팅합니다.

### 일일 보상 로직

`PlayerGrain`은 다음 상태를 관리합니다.

- Player ID
- Gold
- 마지막 일일 보상 수령일

동일 플레이어가 같은 날 다시 보상을 요청하면 중복 지급을 차단합니다.

개발자는 다음 내용을 담당합니다.

- 보상 지급 조건
- Gold 증가량
- 중복 수령 판정
- 상태 저장 시점
- API 응답 결과

Orleans는 다음 내용을 담당합니다.

- Grain 활성화와 비활성화
- Grain 위치 탐색
- Grain 호출 라우팅
- 동일 Grain 요청의 기본 순차 처리
- Silo Membership과 장애 감지
- 장애 후 다른 Silo에서 Grain 재활성화

### PostgreSQL 저장 구조

PostgreSQL은 크게 두 종류의 Orleans 데이터를 관리합니다.

#### Grain 상태

`OrleansStorage` 테이블에는 PlayerGrain의 상태가 저장됩니다.

- Player ID
- Gold
- 마지막 보상 수령일

Grain이 다른 Silo에서 다시 활성화되거나 전체 애플리케이션이 재시작되면 PostgreSQL에서 기존 상태를 읽습니다.

#### Cluster Membership

다음 테이블은 Silo의 클러스터 참여 상태를 관리합니다.

```text
OrleansMembershipTable
OrleansMembershipVersionTable
```

주요 확인 값:

```text
Status 3 = Active
Status 6 = Dead
```

`IAmAliveTime`은 살아 있는 Silo가 주기적으로 갱신하는 시간입니다.

### 프로젝트 구조 예시

```text
PatimaRewardServer/
├─ Grains/
│  ├─ IPlayerGrain.cs
│  ├─ PlayerGrain.cs
│  └─ PlayerModels.cs
├─ docker/
│  └─ postgres/
│     └─ init/
│        ├─ 01-orleans-main.sql
│        ├─ 02-orleans-persistence.sql
│        ├─ 03-orleans-clustering.sql
│        └─ 04-orleans-clustering-migration.sql
├─ Program.cs
├─ PatimaRewardServer.csproj
├─ Dockerfile
├─ compose.yaml
├─ .dockerignore
├─ .gitignore
├─ .env.example
└─ README.md
```

### 환경 변수 설정

프로젝트 루트에서 `.env.example`의 .example을 제거해 `.env`를 만듭니다.
본인의 환경에 맞게 `.env`를 수정하면 되며, 실제 설정을 넣고 Git에는 올리지 않도록 주의합니다.

### 실행 방법

#### 1. Compose 설정 확인

```powershell
docker compose config
```

이 명령은 YAML 문법, 들여쓰기, 환경 변수 치환, 서비스별 최종 설정을 확인합니다.

주의: 출력에 실제 비밀번호가 포함될 수 있으므로 로그나 화면을 외부에 공유하지 않습니다.

#### 2. 이미지 빌드 및 컨테이너 실행

```powershell
docker compose up --build -d
```

- `up`: 서비스 생성 및 실행
- `--build`: Silo 애플리케이션 이미지를 다시 빌드
- `-d`: 백그라운드 실행

#### 3. 실행 상태 확인

```powershell
docker compose ps
```

정상 상태 예시:

```text
patima-postgres   running (healthy)
patima-silo-1     running
patima-silo-2     running
```

#### 4. 로그 확인

```powershell
docker compose logs --tail=100 postgres
docker compose logs --tail=100 silo1
docker compose logs --tail=100 silo2
```

#### 5. 컨테이너 종료

```powershell
docker compose down
```

이 명령은 컨테이너와 Compose 네트워크를 제거하지만 Named Volume은 유지합니다. 따라서 PostgreSQL 데이터도 유지됩니다.

### 주요 API

#### 플레이어 조회

```http
GET /players/{playerId}
```

```powershell
Invoke-RestMethod `
  -Method Get `
  -Uri "http://localhost:5001/players/player-100"
```

#### 일일 보상 수령

```http
POST /players/{playerId}/daily-reward
```

```powershell
Invoke-RestMethod `
  -Method Post `
  -Uri "http://localhost:5001/players/player-100/daily-reward"
```

#### 동시 요청 테스트

```http
POST /players/{playerId}/daily-reward/concurrency-test?count=10
```

```powershell
Invoke-RestMethod `
  -Method Post `
  -Uri "http://localhost:5001/players/player-100/daily-reward/concurrency-test?count=10"
```

#### 플레이어 초기화

```http
POST /players/{playerId}/reset
```

```powershell
Invoke-RestMethod `
  -Method Post `
  -Uri "http://localhost:5001/players/player-100/reset"
```

---

## 4. 실행과 설정에서 주의할 부분

### PostgreSQL 연결 주소

로컬에서 실행하는 애플리케이션은 `Host=localhost`를 사용할 수 있습니다.

하지만 Silo가 Docker 컨테이너 안에서 실행될 때 `localhost`는 PostgreSQL이 아니라 Silo 컨테이너 자기 자신을 의미합니다.

따라서 Compose 네트워크에서는 PostgreSQL 서비스 이름을 사용해야 합니다.

```text
Host=postgres
```

### PostgreSQL 준비 전에 Silo가 시작되는 문제 (반드시 확인 필요1)

단순한 `depends_on`은 PostgreSQL 컨테이너의 시작 순서만 보장하고, 실제로 DB 연결이 가능한 상태까지 기다려주지는 않습니다.

따라서 PostgreSQL에 Healthcheck를 추가하고 Silo가 `service_healthy` 상태를 기다리게 구성했습니다.

```yaml
healthcheck:
  test: ["CMD-SHELL", "pg_isready -U ${POSTGRES_USER} -d ${POSTGRES_DB}"]
  interval: 5s
  timeout: 5s
  retries: 10
  start_period: 10s
```

```yaml
depends_on:
  postgres:
    condition: service_healthy
```

이 설정이 없으면 다음 오류가 발생할 수 있습니다.

```text
Failed to connect to postgres:5432
Connection refused
```

### Orleans SQL 초기화 (반드시 확인 필요1)

Orleans ADO.NET Provider를 사용하려면 PostgreSQL에 Orleans 전용 SQL 스크립트를 적용해야 합니다.
기존에는 직접 내가 SQL 을 실행해주었지만, Container 에서 이를 사용하기 위해 volume 생성시 자동으로 init하게 하였습니다.

실행 순서:

```text
01-orleans-main.sql
02-orleans-persistence.sql
03-orleans-clustering.sql
04-orleans-clustering-migration.sql
```

주요 생성 대상:

```text
OrleansQuery
OrleansStorage
OrleansMembershipTable
OrleansMembershipVersionTable
```

SQL 파일은 다음 경로에 마운트합니다.

```yaml
- ./docker/postgres/init:/docker-entrypoint-initdb.d:ro
```

### 초기화 SQL은 최초 볼륨 생성 시에만 실행됨

PostgreSQL 이미지의 `/docker-entrypoint-initdb.d` 스크립트는 데이터 디렉터리가 비어 있는 최초 초기화 시점에만 실행됩니다.

이미 PostgreSQL 볼륨이 생성된 상태에서 SQL 파일을 추가해도 자동으로 다시 실행되지 않습니다.

이 때문에 다음 오류가 발생할 수 있습니다.

```text
relation "orleansquery" does not exist
```

테스트 DB를 처음부터 초기화해야 할 때:

```powershell
docker compose down -v
```

주의:

```text
-v 옵션은 PostgreSQL Named Volume과 모든 저장 데이터를 삭제합니다.
```

볼륨 확인:

```powershell
docker volume ls
```

평소 재시작에는 `-v`를 사용하지 않습니다.

```powershell
docker compose down
docker compose up -d
```

### Docker 빌드에서 로컬 obj가 섞이는 문제

로컬 Windows의 `obj` 폴더가 Docker의 Linux용 restore 결과를 덮어쓰면 다음 오류가 발생할 수 있습니다.

```text
NETSDK1064: Package ... was not found
```

이를 방지하기 위해 `.dockerignore`에 다음 폴더를 추가합니다.

```text
bin/
obj/
publish-test/
.git/
.vs/
```

### Orleans SQL 버전 호환성

사용 중인 Orleans NuGet 패키지 버전과 SQL 스크립트 버전이 맞지 않으면 필요한 QueryKey가 누락될 수 있습니다.

본 프로젝트에서는 다음 항목이 누락되어 별도 Migration SQL을 적용했습니다.

```text
CleanupDefunctSiloEntriesKey
```

Orleans 패키지를 업데이트할 때는 ADO.NET SQL 스크립트와 Migration도 함께 확인해야 합니다.

### ClusterId와 ServiceId

두 Silo가 하나의 클러스터를 구성하려면 반드시 같은 값을 사용해야 합니다.

- `ClusterId`: 같은 실행 클러스터를 구분
- `ServiceId`: Grain 영속 상태를 사용하는 논리 서비스 구분

`ServiceId`를 변경하면 기존 PostgreSQL 데이터가 남아 있어도 다른 서비스의 상태처럼 취급되어 기존 Grain 상태가 보이지 않을 수 있습니다.

### Storage Provider 이름

`PlayerGrain`의 PersistentState 선언과 `Program.cs`의 Storage Provider 이름은 일치해야 합니다.

```csharp
[PersistentState("player", "playerStore")]
```

```csharp
.AddAdoNetGrainStorage("playerStore", options =>
{
    // ...
});
```

한쪽 이름만 바꾸면 Provider를 찾지 못해 Grain 활성화에 실패할 수 있습니다.

---

## 5. 직접 테스트하며 확인한 사항

### 두 Silo가 하나의 Cluster에 참여하는지 확인

MembershipTable을 조회해 동일한 `DeploymentId` 아래에 두 Silo가 등록되는 것을 확인했습니다.

확인 결과:

- 두 Silo의 최신 실행 행이 `Status = 3`
- 각 Silo의 Docker 네트워크 주소가 다름
- `IAmAliveTime`이 지속적으로 갱신됨
- 두 Silo가 동일한 ClusterId 아래에서 동작함

### 서로 다른 HTTP 포트에서 동일 Grain 조회

Silo 1의 HTTP API를 통해 플레이어 보상을 지급한 뒤, Silo 2의 HTTP API에서 같은 플레이어를 조회했습니다.

```text
POST localhost:5001/players/player-100/daily-reward
GET  localhost:5002/players/player-100
```

두 요청이 동일한 `PlayerGrain("player-100")` 상태를 사용하는 것을 확인했습니다.

### 동일 Grain 동시 요청 처리

동일 플레이어에 대해 여러 일일 보상 요청을 동시에 전달했습니다.

확인 결과:

- 하나의 요청만 보상 지급 성공
- 나머지 요청은 이미 수령한 상태로 처리
- Gold가 한 번만 증가
- 동일 Grain에 대한 요청이 기본적으로 순차 처리됨

단, 외부 결제 서버나 외부 API 호출이 포함된다면 별도의 요청 ID와 멱등성 처리가 필요합니다.

### Silo 장애와 Membership 상태 변화

두 Silo가 모두 Active 상태인 것을 확인한 뒤 Silo 하나를 종료했습니다.

```powershell
docker stop patima-silo-1
```

확인 결과:

```text
장애 전
Silo 1 = Active
Silo 2 = Active

장애 감지 후
Silo 1 = Dead
Silo 2 = Active
```

MembershipTable에서 종료된 Silo의 상태가 일정 시간 후 `Status = 6`으로 변경되는 것을 확인했습니다.(다시 켜면 3으로 변경)

### Silo 장애 후 다른 Silo에서 Grain 조회

플레이어 상태를 저장한 뒤 Silo 하나를 종료하고, 남아 있는 Silo의 HTTP API를 통해 같은 플레이어를 조회했습니다.

확인 결과:

- 종료된 Silo 대신 다른 Silo에서 Grain이 재활성화됨
- PostgreSQL에 저장된 기존 Gold가 복구됨
- 클라이언트가 Grain의 실제 물리 위치를 직접 관리할 필요가 없음

### 전체 컨테이너 재생성 후 상태 유지

```powershell
docker compose down
docker compose up -d
```

확인 결과:

- PostgreSQL 데이터 유지
- 이전 PlayerGrain 상태 유지
- 다시 활성화된 Grain이 기존 Gold를 정상적으로 읽음
- 컨테이너와 데이터의 생명주기가 분리되어 있음을 확인

### 볼륨 삭제 시 초기화 확인

```powershell
docker compose down -v
```

이 명령을 사용하면 PostgreSQL 데이터가 삭제되고, 다음 실행 시 새로운 볼륨에서 Orleans SQL 초기화가 다시 수행되는 것을 확인했습니다.

---

## 6. 주의 사항

### 학습용 프로젝트

본 프로젝트는 Microsoft Orleans의 기본 실행 구조를 직접 확인하기 위한 학습용 프로젝트입니다.

실제 운영 환경에서 필요한 다음 항목은 구현 범위에 포함하지 않았습니다.

- 사용자 인증과 권한 관리
- API Gateway 및 Load Balancer
- TLS/HTTPS
- Secret Manager
- 분산 추적
- 메트릭과 알람
- 중앙 로그 수집
- 무중단 배포
- 데이터 백업과 복구 정책
- 상태 스키마 Migration 전략
- 대규모 부하 테스트
- 외부 결제 및 메시지 시스템 연동
- 멱등성 키 저장소
- 다중 리전 구성

### 비밀번호 관리

실제 비밀번호가 포함된 `.env` 파일은 Git에 커밋하지 않습니다.

```gitignore
.env
bin/
obj/
.vs/
publish-test/
```

Git에는 `.env.example`만 포함합니다.

### 볼륨 삭제 주의

다음 명령은 PostgreSQL 데이터를 모두 삭제합니다.

```powershell
docker compose down -v
```

단순 재시작이나 컨테이너 재생성에는 다음 명령을 사용합니다.

```powershell
docker compose down
docker compose up -d
```

### Reset API

`reset` API는 테스트 편의를 위해 만든 기능입니다.

실제 운영 서버에서는 인증 없이 플레이어 데이터를 초기화할 수 있는 API를 외부에 노출하면 안 됩니다.

### 같은 Grain의 순차 처리 범위

Orleans의 기본 Grain 실행 모델은 동일 Grain 요청을 순차 처리하는 데 도움을 줍니다.

하지만 다음 문제까지 자동으로 해결하지는 않습니다.

- 네트워크 재시도로 인한 외부 결제 중복
- 외부 API의 중복 호출
- 서로 다른 Grain 사이의 트랜잭션
- DB 외부 시스템과의 원자성
- 잘못된 비즈니스 규칙

이러한 경우 별도의 멱등성, 트랜잭션, 재시도 및 보상 처리 전략이 필요합니다.

---

## 정리

```text
개발자
- 비즈니스 규칙
- Grain 상태 모델
- 상태 변경
- 저장 시점
- 실패 및 중복 처리 정책

Orleans
- Grain 활성화
- Grain 위치 탐색
- 요청 라우팅
- 동일 Grain의 기본 순차 실행
- Silo Membership 관리
- 장애 감지
- 다른 Silo에서 Grain 재활성화

PostgreSQL
- Grain 상태 영속화
- Cluster Membership 정보 저장
- Orleans ADO.NET Query 정의 저장

Docker Compose
- PostgreSQL과 다중 Silo 실행 환경 재현
```

최종적으로 Docker Compose 환경에서 PostgreSQL 1개와 Orleans Silo 2개를 구성하고, 동일 Grain 상태 공유, 동시 요청 처리, Membership 상태 변화, Silo 장애 후 재활성화, 전체 컨테이너 재생성 이후의 상태 영속성을 직접 확인했습니다.
