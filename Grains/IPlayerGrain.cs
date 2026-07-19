using Orleans;

namespace PatimaRewardServer.Grains;

/// <summary>
/// 플레이어 한 명이 수행할 수 있는 기능을 정의합니다.
/// Grain Key로 문자열 playerId를 사용합니다.
/// </summary>
public interface IPlayerGrain : IGrainWithStringKey
{
    Task<PlayerSnapshot> GetSnapshotAsync();

    Task<ClaimDailyRewardResult> ClaimDailyRewardAsync();

    /// <summary>
    /// 개발 테스트용 초기화 기능입니다.
    /// 실제 운영 환경에서는 외부에 공개하면 안 됩니다.
    /// </summary>
    Task ResetAsync();
}