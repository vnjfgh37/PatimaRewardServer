using Orleans;
using Orleans.Runtime;

namespace PatimaRewardServer.Grains;

public sealed class PlayerGrain(
    [PersistentState(
        stateName: "player",
        storageName: "playerStore")]
    IPersistentState<PlayerState> state,
    ILogger<PlayerGrain> logger)
    : Grain, IPlayerGrain
{
    private const int DailyRewardGold = 100;

    public Task<PlayerSnapshot> GetSnapshotAsync()
    {
        var snapshot = new PlayerSnapshot
        {
            PlayerId = this.GetPrimaryKeyString(),
            Gold = state.State.Gold,
            LastDailyRewardDateUtc =
                state.State.LastDailyRewardDateUtc,
            DailyRewardClaimCount =
                state.State.DailyRewardClaimCount
        };

        return Task.FromResult(snapshot);
    }

    public async Task<ClaimDailyRewardResult> ClaimDailyRewardAsync()
    {
        string todayUtc =
            DateTime.UtcNow.ToString("yyyy-MM-dd");

        // 서버의 PlayerGrain이 현재 상태를 최종 확인합니다.
        if (state.State.LastDailyRewardDateUtc == todayUtc)
        {
            logger.LogInformation(
                "Daily reward rejected. PlayerId={PlayerId}, Date={Date}",
                this.GetPrimaryKeyString(),
                todayUtc);

            return new ClaimDailyRewardResult
            {
                Granted = false,
                Message = "오늘의 보상을 이미 수령했습니다.",
                RewardGold = 0,
                GoldAfter = state.State.Gold,
                RewardDateUtc = todayUtc
            };
        }

        state.State.Gold += DailyRewardGold;
        state.State.LastDailyRewardDateUtc = todayUtc;
        state.State.DailyRewardClaimCount++;

        await state.WriteStateAsync();

        logger.LogInformation(
            "Daily reward granted. PlayerId={PlayerId}, RewardGold={RewardGold}, GoldAfter={GoldAfter}",
            this.GetPrimaryKeyString(),
            DailyRewardGold,
            state.State.Gold);

        return new ClaimDailyRewardResult
        {
            Granted = true,
            Message = "오늘의 보상이 지급되었습니다.",
            RewardGold = DailyRewardGold,
            GoldAfter = state.State.Gold,
            RewardDateUtc = todayUtc
        };
    }

    public async Task ResetAsync()
    {
        state.State = new PlayerState();

        await state.WriteStateAsync();

        logger.LogWarning(
            "Player state reset for development. PlayerId={PlayerId}",
            this.GetPrimaryKeyString());
    }
}