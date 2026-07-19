using Orleans.Configuration;
using PatimaRewardServer.Grains;

var builder = WebApplication.CreateBuilder(args);
var invariant = "Npgsql";
var connectionString =
       builder.Configuration.GetConnectionString("OrleansStorage")
       ?? throw new InvalidOperationException(
           "OrleansStorage 연결 문자열이 없습니다.");

// ASP.NET Core 프로세스 안에서 Orleans Silo를 함께 실행합니다.
builder.Host.UseOrleans(siloBuilder =>
{

    // 로컬 개발용 단일 Silo 클러스터입니다.
    //siloBuilder.UseLocalhostClustering();
    siloBuilder.Configure<ClusterOptions>(options =>
    {
        options.ClusterId = "patima-reward-dev";
        options.ServiceId = "patima-reward-service";
    });

    // DB 를 활용한 다중 Silo 클러스터입니다.
    siloBuilder.UseAdoNetClustering(options =>
    {
        options.Invariant = invariant;
        options.ConnectionString = connectionString;
    });

    // 플레이어 상태를 프로세스 메모리에 저장합니다.(테스트 용)
    //siloBuilder.AddMemoryGrainStorage("playerStore");

    siloBuilder.AddAdoNetGrainStorage(
        "playerStore",
        options =>
        {
            options.Invariant = invariant;
            options.ConnectionString = connectionString;
        });

});

var app = builder.Build();

app.MapGet("/", () =>
{
    return Results.Ok(new
    {
        service = "Patima Reward Practice Server",
        framework = "ASP.NET Core + Microsoft Orleans",
        status = "running"
    });
});

// 플레이어 상태 조회
app.MapGet(
    "/players/{playerId}",
    async (
        string playerId,
        IGrainFactory grainFactory) =>
    {
        IPlayerGrain playerGrain =
            grainFactory.GetGrain<IPlayerGrain>(playerId);

        PlayerSnapshot snapshot =
            await playerGrain.GetSnapshotAsync();

        return Results.Ok(snapshot);
    });

// 일일 보상 수령
app.MapPost(
    "/players/{playerId}/daily-reward",
    async (
        string playerId,
        IGrainFactory grainFactory) =>
    {
        IPlayerGrain playerGrain =
            grainFactory.GetGrain<IPlayerGrain>(playerId);

        ClaimDailyRewardResult result =
            await playerGrain.ClaimDailyRewardAsync();

        return result.Granted
            ? Results.Ok(result)
            : Results.Conflict(result);
    });

// 동일 플레이어에게 여러 요청을 동시에 보내는 테스트
app.MapPost(
    "/players/{playerId}/daily-reward/concurrency-test",
    async (
        string playerId,
        int? count,
        IGrainFactory grainFactory) =>
    {
        int requestCount =
            Math.Clamp(count ?? 10, 1, 100);

        IPlayerGrain playerGrain =
            grainFactory.GetGrain<IPlayerGrain>(playerId);

        Task<ClaimDailyRewardResult>[] tasks =
            Enumerable.Range(0, requestCount)
                .Select(_ =>
                    playerGrain.ClaimDailyRewardAsync())
                .ToArray();

        ClaimDailyRewardResult[] results =
            await Task.WhenAll(tasks);

        return Results.Ok(new
        {
            playerId,
            requestCount,
            grantedCount =
                results.Count(result => result.Granted),
            rejectedCount =
                results.Count(result => !result.Granted),
            results
        });
    });

// 개발 테스트용 플레이어 상태 초기화
app.MapPost(
    "/players/{playerId}/reset",
    async (
        string playerId,
        IGrainFactory grainFactory) =>
    {
        IPlayerGrain playerGrain =
            grainFactory.GetGrain<IPlayerGrain>(playerId);

        await playerGrain.ResetAsync();

        return Results.NoContent();
    });

app.Run();