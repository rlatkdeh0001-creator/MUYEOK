using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using static Growth;

internal sealed record Report(string DataSha256, string StartCity, ulong Seed, string Difficulty, string Rival,
    Dictionary<string, string> CityNames, Control Baseline, RunData Split, RunData Single)
{
    static readonly JsonSerializerOptions Options = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, RespectRequiredConstructorParameters = true
    };
    internal byte[] Json() => JsonSerializer.SerializeToUtf8Bytes(this, Options);
    internal static Report Read(byte[] bytes) => JsonSerializer.Deserialize<Report>(bytes, Options)
        ?? throw new InvalidDataException("빈 원자료");

    internal string Markdown()
    {
        string[] labels = ["길 없음", "흙길", "자갈길", "포장도로", "제국길"];
        string Label(string t) => labels[Array.IndexOf(Tiers, t)];
        var b = new StringBuilder();
        b.AppendLine("# R2 길 개통·승급 — 60년 방치\n");
        b.AppendLine($"- 입력 SHA-256: `{DataSha256}`");
        b.AppendLine($"- {CityNames.Count}개 도시, {CityNames[StartCity]} 출발, 시드 {Seed}, 보통({Difficulty}) 라이벌 1명({Rival}, 시작 500).");
        b.AppendLine(CultureInfo.InvariantCulture, $"- 기본 자금 {Baseline.StartingCash}: {Baseline.TargetDay}일 요청 → {Baseline.Day}일 {(Baseline.Bankrupt ? "파산" : "도달, 미파산")} (잔액 {Baseline.Cash:F2}).");
        b.AppendLine("- 별도 세계에서 생성 후 관측자만 1,000,000으로 증액. 나머지는 입력 그대로. 분할·단일 CatchUp 이력 및 최종 상태 일치.\n");
        b.AppendLine("## 실제 도달일별 등급 (쌍)\n");
        b.AppendLine($"|경과일|{string.Join('|', labels)}|합계|누적 개통|누적 승급|관측자 잔액|라이벌 파산|");
        b.AppendLine("|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|:---:|");
        foreach (var p in Split.Points)
        {
            var counts = p.Counts;
            int opened = Split.Changes.Take(p.ChangeCount).Count(c => c.Tier == "dirt");
            b.AppendLine(CultureInfo.InvariantCulture, $"|{p.Day}|{string.Join('|', counts.Values)}|{counts.Values.Sum()}|{opened}|{p.ChangeCount - opened}|{p.Cash:F2}|{(p.RivalBankrupt ? "예" : "아니요")}|");
        }
        b.AppendLine("\n## 전체 접경 쌍과 누적 경과일별 변화 (— = 변화 없음)\n");
        b.AppendLine("|접경 쌍|시작|360일|720일|21600일 (60년)|개통·승급 이력|");
        b.AppendLine("|---|---|---|---|---|---|");
        var maps = Split.Points.Select(p => Map(p.Links)).ToArray();
        var history = Split.Changes.ToLookup(e => Pair(e.A, e.B), e =>
            $"{e.Day}일 {(e.Tier == "dirt" ? "개통" : "승급")} → {Label(e.Tier)}");
        foreach (var link in Split.Points[0].Links)
        {
            var key = Pair(link.A, link.B);
            var snapshots = string.Join('|', maps.Select(m => Label(m[key])));
            var events = string.Join("; ", history[key].DefaultIfEmpty("—"));
            b.AppendLine($"|{CityNames[link.A]}–{CityNames[link.B]}|{snapshots}|{events}|");
        }
        return b.ToString().ReplaceLineEndings("\n");
    }
}
