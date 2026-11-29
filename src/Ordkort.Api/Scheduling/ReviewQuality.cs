namespace Ordkort.Api.Scheduling;

/// <summary>按钮对应的 SM-2 评分，数值由算法规则决定，不是从零连续编号。</summary>
public enum ReviewQuality
{
    Again = 1,
    Hard = 3,
    Good = 4,
    Easy = 5
}
