using Orleans;

namespace PatimaRewardServer.Grains;

/// <summary>
/// Grain 내부에서 관리할 플레이어 상태입니다.
/// </summary>
[GenerateSerializer]
public sealed class PlayerState
{
    [Id(0)]
    public int Gold {get; set;}

    [Id(1)]
    public string? LastDailyRewardDateUtc {get; set;}

    [Id(2)]
    public int DailyRewardClaimCount {get; set;}
}

/// <summary>
/// 외부 API에 반환할 플레이어 상태입니다.
/// </summary>
[GenerateSerializer]
public sealed class PlayerSnapshot
{
    [Id(0)]
    public string PlayerId { get; set; } = string.Empty;

    [Id(1)]
    public int Gold { get; set; }

    [Id(2)]
    public string? LastDailyRewardDateUtc { get; set; }

    [Id(3)]
    public int DailyRewardClaimCount { get; set; }
}

/// <summary>
/// 일일 보상 지급 결과입니다.
/// </summary>
[GenerateSerializer]
public sealed class ClaimDailyRewardResult
{
    [Id(0)]
    public bool Granted { get; set; }

    [Id(1)]
    public string Message { get; set; } = string.Empty;

    [Id(2)]
    public int RewardGold { get; set; }

    [Id(3)]
    public int GoldAfter { get; set; }

    [Id(4)]
     public string RewardDateUtc { get; set; } = string.Empty;
}
  