namespace Stepler.Core.Models;

/// <summary>Модель, доступная в OpenCode. <see cref="Value"/> готов к передаче в API как provider/model.</summary>
public sealed record AgentModelInfo(string Value, string Title, bool IsFree, int Context);
