namespace Ordkort.Api.Models;

// 实体的公共基类：主键由数据库生成，创建时间由调用方提供。
public abstract class Entity
{
    public int Id { get; private set; }
    public DateTimeOffset CreatedAt { get; init; }
}
