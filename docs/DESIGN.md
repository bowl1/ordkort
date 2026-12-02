# Ordkort 开发文档

Nov 27, 2026 · @Bowen

## 项目概述

Ordkort 是一个用间隔重复记忆丹麦语常用动词的 C# / ASP.NET Core 应用，目标是用一周做出一个结构清楚、有测试、可演示的作品集项目。

**要做的：**

- 预置一份常用丹麦语动词表，含现在时、过去时、过去分词和中英文释义
- 按 SM-2 算法安排每张卡的下次复习时间
- 提供固定卡组与词卡的查询、复习和统计 REST API；用户不新增、编辑或删除词汇内容
- 一个翻卡片的复习界面

**第一版不做的：** 用户注册和多用户、名词和形容词、语音朗读、手机应用。这些放在最后一节的后续扩展里。

**使用者：** 我自己，以及任何在学丹麦语的人。面试时它用来展示 C# 后端、数据建模、算法实现和测试能力。

## 技术栈

后端用 .NET 10 和 ASP.NET Core，数据库用 PostgreSQL，只选标准、入门友好的工具。

| 用途 | 选择 | 说明 |
| --- | --- | --- |
| 运行时 | .NET 10 | 当前长期支持版本 |
| Web API | ASP.NET Core Minimal API | 接口按功能分到几个 Endpoints 文件 |
| 数据访问 | Entity Framework Core | 用迁移（migrations）管理表结构 |
| 数据库 | PostgreSQL | 本地用 Docker Compose 启动；EF Core 提供程序用 Npgsql |
| 接口文档 | OpenAPI + 接口文档界面 | 新版模板默认不带 Swagger 界面，需另外加包 |
| 测试 | xUnit + WebApplicationFactory + Testcontainers | 单元测试和接口集成测试，测试时自动启动临时 PostgreSQL |
| 时间 | TimeProvider | 测试里可以控制“现在”，用于测试复习日期 |
| 前端 | React + Vite | TypeScript，调用后端 REST API；我最熟悉，做得最快 |
| CI | GitHub Actions | 每次推送自动构建并跑测试 |
| 部署（可选） | Static Web Apps + App Service + Bicep | GitHub 发布前端，托管 PostgreSQL |

## 系统架构

采用接口、服务、数据三层结构，业务逻辑集中在服务层，接口层和数据库都可以替换。

&#91;embedded content: Ordkort 三层架构 · 接口、服务、数据\]

图中的 SchedulingService 在代码里是 `IScheduler` 接口和它的实现 `Sm2Scheduler`。它只被 ReviewService 调用，自己不访问数据库，所以最容易写单元测试。

**一次复习请求的流程：**

1. 前端发送 `POST /api/cards/42/review`，内容为 `{ "quality": 4 }`。
2. 接口层校验质量分，调用 `ReviewService`。
3. `ReviewService` 从数据库取出 42 号卡，把当前状态交给 `IScheduler`。
4. `Sm2Scheduler` 算出新的间隔、难度系数和下次复习时间，返回一个 `ScheduleResult`。
5. `ReviewService` 调用 `card.ApplySchedule(result)` 更新卡片，新增一条复习记录，在同一次保存中写入数据库。
6. 接口层返回更新后的卡片状态。

这个规模不需要 Clean Architecture、CQRS 或拆分类库，那会显得过度设计。

## 项目结构

一个解决方案里只有两个项目：API 和测试。这个规模不需要拆成多个类库。

```
Ordkort/
├── Ordkort.sln
├── AGENTS.md                   # 给 Codex 的规则
├── TASKS.md                    # 拆细的任务和 SM-2 测试用例
├── docs/DESIGN.md              # 本文档导出的 Markdown
├── src/Ordkort.Api/
│   ├── Program.cs              # 启动、依赖注入、路由注册
│   ├── Endpoints/              # DeckEndpoints、CardEndpoints、ReviewEndpoints、StatsEndpoints
│   ├── Scheduling/             # ReviewQuality、CardState、ScheduleResult、IScheduler、Sm2Scheduler
│   ├── Services/               # ReviewService、StatsService
│   ├── Data/
│   │   ├── AppDbContext.cs
│   │   ├── SeedData.cs         # 启动时导入动词表
│   │   ├── verbs.json          # 动词表
│   │   └── Migrations/
│   ├── Models/                 # Entity（基类）、Deck、Card、ReviewLog
│   └── Dtos/                   # 请求和响应的数据格式
├── frontend/                   # React + Vite 复习界面
├── tests/Ordkort.Tests/
│   ├── Scheduling/             # Sm2SchedulerTests
│   ├── Models/                 # CardTests
│   ├── Infrastructure/         # PostgresFixture、ApiFactory
│   └── Api/                    # 接口测试
├── docker-compose.yml          # 本地启动 PostgreSQL
├── .github/workflows/ci.yml
└── README.md
```

前端用 React + Vite + TypeScript，放在 `frontend/`，通过 `VITE_API_URL` 访问后端。云端由 Static Web Apps Free 托管 React，GitHub Actions 构建和部署；App Service 只发布 .NET API，PostgreSQL 和 Key Vault 独立保留。

**卡组列表（T5.1）：**

- `frontend/src/api/decks.ts` 定义与 DeckResponse 对应的 Deck 接口，并通过原生 fetch 调用 `GET /api/decks`。API 地址默认为 `http://localhost:5000`，可通过 `VITE_API_URL` 覆盖；这些配置是公开的，不存放数据库密码。
- App 使用 useState 管理卡组、加载状态和错误，useEffect 发起请求。组件卸载或重新请求时取消旧请求，避免旧结果覆盖当前页面。HTTP 非成功状态和网络错误均显示可重试提示。
- 列表展示名称、description（缺省时显示固定词表说明）和 dueCount；顶部汇总当前列表的卡组数与待复习数。不硬编码卡组数量，不计算尚未提供的词卡总数，不提供新增、编辑或删除按钮。
- 提供加载中、空列表、失败重试状态；桌面两列、窄屏一列，标题和状态具有语义标签。卡组列表通过“开始复习 / 查看复习”按钮进入 T5.2 的复习页。
- Vite 开发服务器固定 `localhost:5173` 并启用 strictPort，端口被占用时不静默换端口。开发 CORS 策略在 Development 启用，精确允许 `http://localhost:5173` 和 `http://127.0.0.1:5173` 两个来源、GET/POST 和 Content-Type，不允许跨域凭据；Production 不使用开发策略；云端精确来源规则见 T6.1i。没有更改业务 API 或数据库模型。
- 使用官方 React/TypeScript 模板的基础依赖和 Oxlint；不添加前端测试框架、路由或状态管理库。验证命令为 npm run build / npm run lint；CORS 使用 WebApplicationFactory 测试允许来源、其他来源和生产环境，以及 GET/JSON POST 预检。


**翻卡复习（T5.2）：**

- App 保存选中的 Deck，渲染 ReviewScreen；退出复习时刷新卡组列表和待复习数量。采用简单组件状态切换，不增加路由库，刷新浏览器会回到卡组列表。
- `api/config.ts` 共享 API 地址；`api/cards.ts` 定义 Card、ReviewQuality 和 ReviewResponse，调用现有到期接口（limit=20）与提交复习接口。不在前端重新实现 SM-2。
- 卡片正面只显示不定式，翻面后显示变位、中英文释义、例句、中文翻译、用法和已有音标。可空学习字段缺失时不渲染该区域；发音播放仍是后续内容。
- 评分按钮 Again / Hard / Good / Easy 对应分数 1 / 3 / 4 / 5，快捷键按顺序是 1 / 2 / 3 / 4。只在翻面后允许评分；忽略按键长按重复事件、组合键和编辑控件中的输入。换卡或翻面时把焦点移到当前单词，键盘事件在复习区域内处理。
- 同时使用 saving 状态禁用按钮，以及同步变化的 ref 拦截快速重复操作；提交期间不允许通过页面按钮退出。只在 POST 成功确认后移除当前卡、增加本轮计数并展示下一张正面。
- 评分失败保留当前卡，不自动重发 POST；请求出错可能发生在服务端已经保存之后。页面提示重新同步，通过重新读取到期列表继续，避免盲目重发造成重复复习。GET 在组件卸载或换批时取消；POST 的客户端中断不代表数据库回滚。
- 每批结束会重新读取到期卡，只有后端返回空列表才显示“All caught up”；不是取满 20 张后就假定整组完成。本轮已复习数是当前页面成功提交次数，重新同步无法确认的提交不计入此本地数字，数据库统计仍以日志为准。
- 提供加载、加载失败重试、保存状态、保存结果未确认提示和完成页；窄屏评分按钮为两列。前端 build / lint 与后端回归测试是自动验证；实际翻面、快捷键、错误重试和手机布局仍需浏览器检查。


**本机来源修复（T5.3a）：** 浏览器把 localhost 与 127.0.0.1 视为不同来源，开发 CORS 明确列出两者的 HTTP 5173 入口。响应按请求来源返回对应 Access-Control-Allow-Origin；该历史修复未放行其他端口、HTTPS、外部域名及 Production；后续 T6.1i 新增独立的生产精确来源策略，不允许跨域凭据。新增 GET / OPTIONS 测试先确认缺失响应头，再更新允许列表并重建 API；业务 API 与数据模型不变。

**词卡列表、统计与英文界面（T5.3）：**

- 所有前端界面文案、导航、按钮、加载/错误提示、无匹配提示和 HTML 元数据使用英文，页面语言为 en。丹麦语词汇与例句保留 da，中文释义、翻译和用法是学习内容，保留 zh-CN；不改原词表。代码仍使用简短中文注释。
- App 使用一个 View 状态在 Decks、CardList、ReviewScreen、StatsScreen 之间切换；词卡和复习视图携带选中 Deck。刷新浏览器仍回到卡组列表，不新增路由库或写入功能。
- 卡组增加 Browse cards 按钮，进入指定卡组的只读词卡列表。每项展示不定式、已有音标、英文/中文释义和三种变位；原生 details 折叠展示例句、中文翻译和用法，缺失的可选内容不渲染。不提供编辑或删除。
- api/cards.ts 增加 getCards，调用现有 GET /api/decks/{deckId}/cards?search=；用 URLSearchParams 编码查询，提交时去掉首尾空白。CardList 分别保存输入与已提交查询，点击 Search 或按 Enter 才请求，Clear 恢复全部词卡。
- 搜索和重试均设加载状态；组件卸载、换查询时取消旧请求，并忽略已取消请求的回调。显示结果数量、无匹配/空卡组、失败重试。筛选在后端完成，丹麦语不定式及中英文释义均可搜索，特殊通配字符沿用后端的普通字符语义。
- StatsScreen 调用现有 GET /api/stats，显示 Total cards、Due now、Reviews today、Current streak；数字全部来自后端，包含零值。不在前端计算 UTC 日期或连续天数。每次进入页面重新请求，并提供 Refresh、加载和错误重试。
- Stats 页面说明每日统计按 UTC，重复复习分别计数，以及今天未学习时允许接续昨天的 streak。顶部导航在复习页面隐藏，保留其受 saving 状态保护的返回按钮，避免绕过提交保护。
- 桌面词卡列表两列、统计四列；窄屏逐步折为单列，搜索框有显式标签，按钮可通过键盘访问。无新增包、业务 API 或数据库模型变动。
- 自动验证为前端 build/lint、后端测试以及前端实际 API 模块的只读 HTTP 联调；Docker 只重建/替换 frontend，不重启或重置数据库。浏览器无法连接时，实际搜索、展开详情、导航、错误重试和窄屏检查保留为未完成项。


## 面向对象设计

只用面试中讲得清楚、真正有用的几处，不为了用而用。

| 类型 | 体现的概念 | 说明 |
| --- | --- | --- |
| `Entity` | 继承 | 抽象基类，放 `Id` 和 `CreatedAt`；`Deck`、`Card`、`ReviewLog` 继承它，只有这一层 |
| `Card` | 封装 | 复习相关字段都是 `private set`，只能通过 `ApplySchedule(result)` 修改；`IsDue(now)` 判断是否到期；`Card.CreateNew(...)` 设好新卡默认值 |
| `ReviewQuality` | 类型安全 | 枚举：Again = 1、Hard = 3、Good = 4、Easy = 5，接口层把整数转成枚举，不合法返回 400 |
| `CardState`、`ScheduleResult` | 值对象 | 不可变的 `record`，算法的输入和输出 |
| `IScheduler` / `Sm2Scheduler` | 抽象、多态 | 接口定义 `Schedule(state, quality, now)`；以后可以加 `LeitnerScheduler` 而不改 `ReviewService` |
| `ReviewService` | 依赖注入、组合 | 构造函数里接收 `AppDbContext`、`IScheduler`、`TimeProvider`，依赖接口而不是具体类 |

```csharp
public class Card : Entity
{
    public double EaseFactor { get; private set; }
    public int IntervalDays { get; private set; }
    public int Repetitions { get; private set; }
    public DateTimeOffset DueAt { get; private set; }

    public bool IsDue(DateTimeOffset now) => DueAt <= now;

    public void ApplySchedule(ScheduleResult r)
    {
        EaseFactor = r.EaseFactor;
        IntervalDays = r.IntervalDays;
        Repetitions = r.Repetitions;
        DueAt = r.DueAt;
    }
}
```

面试时可以这样讲：卡片自己保护自己的状态，外面不能随便改间隔；算法藏在接口后面，不依赖数据库和时钟，所以能单独测试，也能替换。

## 数据模型

三张表：一个卡组有多张单词卡，一张单词卡有多条复习记录。复习状态直接存在单词卡上，查询“今天该复习哪些”只需按 `DueAt` 筛选。

三种实体都继承 `Entity`，因此各表均包含 `Id` 和 `CreatedAt`。删除卡组会级联删除其词卡及复习记录；删除词卡会级联删除其复习记录。

`AppDbContext` 通过 DI 共享的 NpgsqlDataSource 连接 PostgreSQL；ConnectionStrings:Default（环境变量 ConnectionStrings__Default）提供连接信息，Database:Authentication 区分本地 Password 和云端 ManagedIdentity。T1.3 使用 EF CLI 显式应用迁移；启动时自动迁移和导入留到 T4.1。

**Deck（卡组）**

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| Id | int | 主键 |
| Name | string | 如“常用动词 1–100” |
| Description | string? | 可选 |
| CreatedAt | DateTimeOffset | 创建时间 |

**Card（单词卡）**

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| Id | int | 主键 |
| DeckId | int | 外键，属于哪个卡组 |
| Infinitive | string | 不定式，如 gå |
| Present | string | 现在时，如 går |
| Past | string | 过去时，如 gik |
| PastParticiple | string | 过去分词，如 gået |
| MeaningEn | string | 英文意思 |
| MeaningZh | string | 中文意思 |
| Example | string? | 丹麦语例句，可选 |
| ExampleZh | string? | 对应例句的中文翻译，可选 |
| Usage | string? | 常用搭配及中文用法提示，可选 |
| Pronunciation | string? | 词典音标，可选；保留原词典记音体系 |
| PronunciationText | string? | 丹麦语朗读文本，可选，不使用音标或及物性标记 |
| AudioUrl | string? | 词典录音的绝对 HTTPS 链接，可选 |
| FrequencyRank | int | 词表顺序编号；为兼容既有 API 保留字段名，不代表真实词频 |
| EaseFactor | double | 难度系数，初始 2.5，最低 1.3 |
| IntervalDays | int | 当前复习间隔，初始 0 |
| Repetitions | int | 连续答对次数，初始 0 |
| DueAt | DateTimeOffset | 下次复习时间，新卡为导入时刻 |

**ReviewLog（复习记录）**

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| Id | int | 主键 |
| CardId | int | 外键 |
| ReviewedAt | DateTimeOffset | 复习时间 |
| Quality | int | 质量分，1、3、4、5 |
| IntervalAfter | int | 本次复习后的间隔 |
| EaseAfter | double | 本次复习后的难度系数 |

索引：`Card(DeckId, DueAt)` 用于待复习查询；`Card(DeckId, Infinitive)` 设为唯一，防止重复导入；`ReviewLog(ReviewedAt)` 用于统计。

## API 设计

业务接口在 `/api` 下，JSON 字段用 camelCase。核心是两个接口：取今天待复习的卡，和提交一次复习。

`GET /health` 返回 200（无响应体），用于确认 API 进程可响应请求，不检查数据库连接。开发环境提供 `/openapi/v1.json` 和 `/scalar` 接口文档；生产环境不提供这些文档路由。

| 方法 | 路径 | 作用 |
| --- | --- | --- |
| GET | /api/decks | 列出卡组，含每组待复习数量 |
| GET | /api/decks/{deckId} | 卡组详情 |
| GET | /api/decks/{deckId}/cards | 列出单词卡，支持 `?search=` |
| GET | /api/decks/{deckId}/due?limit=20 | 今天待复习的卡，按 DueAt 从早到晚 |
| POST | /api/cards/{id}/review | 提交复习结果 |
| GET | /api/stats | 词卡总数、当前待复习数、今日复习次数、连续学习天数 |

**统计接口（T4.2）**

- `GET /api/stats` 返回 200 和 `{ "totalCards": 515, "dueCount": 510, "reviewedToday": 5, "streakDays": 3 }`，统计全部卡组；空数据库四项均为 0。
- `totalCards` 是当前词卡总数；`dueCount` 是 `DueAt <= now` 的词卡数，包含逾期和恰好到期的卡，不包含今天晚些时候才到期的卡。
- `reviewedToday` 是 UTC 今日零点起至 now（含）的 ReviewLog 条数。同一卡片多次复习分别计数，不是去重词卡数；未来日志不计入统计。
- `streakDays` 按有复习记录的 UTC 日期去重后计算。今天有复习时从今天向前连续计数；今天还未复习时从昨天向前计数。缺一天即中断；今天和昨天均无复习时为 0。未来日志不计入，也不延续天数。
- StatsService 每次请求只读取一次注入的 TimeProvider，所有统计共享同一 now；只读数据库，不修改排程或日志。日期按 UTC 处理，不依赖服务器本地时区。
- 连续天数来自当前保留的 ReviewLog；应用不提供删除卡片、卡组或日志的接口。多次查询不承诺并发写入期间的事务快照一致性。
- 使用 StatsResponse record 返回四个整数，不返回 EF 实体；StatsEndpoints 只调用服务并返回 HTTP 响应。不增加数据库表或列，不需要新迁移。

**固定词表范围（T4.3）**

应用只使用预置的 515 条词汇。卡组与词卡不提供新增、编辑、删除接口，唯一业务写入入口是提交复习评分。移除 SaveDeckRequest、SaveCardRequest 和写入结果类型；数据库表、原词表和迁移保持不变。旧数据库直接使用，不清空词卡或复习记录，也不自动删除旧版创建过的内容。

- `POST /api/decks`、`PUT/DELETE /api/decks/{deckId}`、`POST /api/decks/{deckId}/cards` 返回 405（已有只读路径不允许该方法）。
- `PUT/DELETE /api/cards/{id}` 返回 404（该路径已移除）。这些操作不修改词卡、卡组或复习历史，也不出现在 OpenAPI 中。

**卡组查询（T1.4，T4.3 简化）**

- `GET /api/decks` 和 `GET /api/decks/{deckId}` 使用同一 DTO：`{ "id": 1, "name": "Common verbs", "description": null, "createdAt": "2026-01-01T09:00:00Z", "dueCount": 0 }`。
- `dueCount` 为该组 `DueAt <= TimeProvider.GetUtcNow()` 的词卡数；列表按 id 升序，空列表为 `[]`。详情不存在时返回 404 ProblemDetails。
- DeckEndpoints 负责 HTTP 响应，DeckService 查询并投影为 DTO；异步查询传递 CancellationToken，不返回 EF 实体。

**词卡查询（T3.1，T4.3 简化）**

- `GET /api/decks/{deckId}/cards?search=`：返回该组的词卡 DTO 列表，按 id 升序。search 去掉首尾空白后，对不定式及中英文释义做不区分大小写的子串匹配；`%`、`_` 和反斜杠按普通字符处理。空 search 返回全部；无匹配时返回 `[]`；卡组不存在返回 404。
- DTO 字段：`id`、`deckId`、`infinitive`、`present`、`past`、`pastParticiple`、`meaningEn`、`meaningZh`、`example`、`exampleZh`、`usage`、`pronunciation`、`pronunciationText`、`audioUrl`、`pronunciationLanguage`（固定 `da-DK`）、`frequencyRank`、`easeFactor`、`intervalDays`、`repetitions`、`dueAt`、`createdAt`。不返回导航属性。
- 同组不定式唯一约束继续作为数据库完整性保护；不再有面向用户的重复创建或 409 分支。

**到期列表（T3.2）**

- `GET /api/decks/{deckId}/due?limit=20` 返回该组 `DueAt <= TimeProvider.GetUtcNow()` 的词卡，包含已逾期及恰好到期的卡，不包含今天晚些时候才到期的卡。
- 按 DueAt 升序，到期时间相同时按 id 升序；先筛选、排序，再限制数量。所有这些操作由 PostgreSQL 执行，返回现有 CardResponse DTO 数组。
- limit 省略时为 20，必须是正的 32 位整数；无效值返回 400 ProblemDetails。先校验参数，再查找卡组。
- 卡组不存在返回 404 ProblemDetails；卡组为空或暂时没有到期词卡返回 200 和 `[]`。本接口只查询，不改变排程状态。

**提交复习（T3.3）**

- `POST /api/cards/{id}/review` 接收整数 quality，仅允许 1、3、4、5。接口先校验评分，再转为 ReviewQuality；缺失、无效评分或无法解析的 JSON 返回 400 ProblemDetails。词卡不存在返回 404 ProblemDetails。
- 成功返回 200 和 ReviewResponse：`cardId`、`repetitions`、`intervalDays`、`easeFactor`、`dueAt`。响应不包含 EF 实体或导航属性。
- ReviewService 依赖 AppDbContext、IScheduler 和 TimeProvider。读取词卡后，将当前状态快照交给排程器，调用 ApplySchedule，新增 ReviewLog，再调用一次 SaveChangesAsync；数据库操作传递 CancellationToken。
- 本次复习只读取一次 UTC 时间；日志的 ReviewedAt / CreatedAt 使用该时间，Quality 保存对应整数，IntervalAfter / EaseAfter 保存排程后的结果。
- 词卡更新与日志插入在同一次保存的数据库事务中提交；任意一项失败则两项都回滚。缺失词卡不调用排程器，也不保存。

**提交复习：请求**

```json
POST /api/cards/42/review
{ "quality": 4 }
```

**提交复习：响应**

```json
{
  "cardId": 42,
  "repetitions": 2,
  "intervalDays": 6,
  "easeFactor": 2.5,
  "dueAt": "2026-12-04T09:00:00+01:00"
}
```

**错误格式：** 统一用 ASP.NET Core 内置的 ProblemDetails。

- 400：参数不合法，比如 `quality` 不是 1、3、4、5 之一
- 404：卡组或单词卡不存在
- 405：向只读的卡组或词卡列表路径发送不支持的写入方法

## SM-2 排程算法

答得越好，下次复习隔得越久；答错就从头开始。算法写在实现 `IScheduler` 接口的 `Sm2Scheduler` 里，不碰数据库，只做计算。

**四个按钮对应的质量分：**

| 按钮 | 质量分 q | 含义 |
| --- | --- | --- |
| Again | 1 | 没记住 |
| Hard | 3 | 记住了，但很吃力 |
| Good | 4 | 稍想一下就记起来 |
| Easy | 5 | 马上记起来 |

**规则：**

1. q < 3：连续答对次数归零，间隔设为 1 天，难度系数不变。
2. q ≥ 3：第一次间隔 1 天，第二次 6 天，之后用本次更新前的难度系数乘以上一次间隔，四舍五入到整天；然后连续答对次数加 1，再按下式更新难度系数。
3. 难度系数最低 1.3。
4. 下次复习时间 = 现在 + 间隔天数。

```latex
EF' = \max\left(1.3,\; EF + 0.1 - (5 - q)\,\bigl(0.08 + 0.02\,(5 - q)\bigr)\right)
```

代入后：Easy 使系数 +0.1，Good 不变，Hard 使系数 −0.14。

**伪代码：**

```csharp
public sealed class Sm2Scheduler : IScheduler
{
    public ScheduleResult Schedule(CardState s, ReviewQuality quality, DateTimeOffset now)
    {
        int q = (int)quality;
        if (q < 3)
            return new(Repetitions: 0, IntervalDays: 1,
                       EaseFactor: s.EaseFactor, DueAt: now.AddDays(1));

        int interval = s.Repetitions switch
        {
            0 => 1,
            1 => 6,
            _ => (int)Math.Round(s.IntervalDays * s.EaseFactor, MidpointRounding.AwayFromZero)
        };
        int diff = 5 - q;
        double ease = Math.Max(1.3, s.EaseFactor + 0.1 - diff * (0.08 + 0.02 * diff));

        return new(s.Repetitions + 1, interval, ease, now.AddDays(interval));
    }
}
```

**边界情况：**

- 质量分只接受 1、3、4、5，其他值在接口层返回 400。
- 难度系数连续下降时停在 1.3，不再更低。
- 过了复习日才来复习，仍按记录的间隔计算，不奖励也不惩罚“迟到”。
- “现在”一律来自注入的 `TimeProvider`，代码里不直接调用 `DateTimeOffset.Now`。

## 种子数据

词汇表来自用户提供的 `verblist copy.pdf`。标题虽为“500 MOST COMMON VERBS IN DANISH”，实际逐行核对为 **515 个不同词条**，包含短语、反身动词及带及物/不及物标记的条目。完整保留，不截断为 500。来源、提取规则和待校对项见 `docs/VERB_DATA.md`。

`Data/verbs.json` 为 UTF-8 数组，每项包含 `{ rank, infinitive, present, past, pastParticiple, en, zh }` 及可选学习字段 `example`、`exampleZh`、`usage`、`pronunciation`、`pronunciationText`、`audioUrl`。rank 使用 PDF 顺序 1–515，不冒充词频排名；写入现有 `FrequencyRank` 字段，保留现有 API 和数据库列名。过去分词由现在完成时去除 har/er 助动词获得，原完成时等额外列保存在 `docs/data/verblist-source.json`。英文释义参考词典整理，中文为结合该词义编写的学习释义；PDF 的疑似拼写错误保留原值并记录。

**导入流程：**

1. 默认启动时先执行迁移，再调用 SeedData 导入；`SeedData:Enabled=false`（环境变量 `SeedData__Enabled=false`）关闭整段启动初始化，供测试自行安排数据库。
2. 若已有任意卡组，跳过创建卡组和词卡。只有空应用才初始化；原词形、释义和复习进度保持不变。
3. 按 rank 升序、每 100 个编号区间建一组：`Common verbs 1–100`、`Common verbs 101–200`……`Common verbs 501–600`，实际数量分别为 100、100、100、100、100、15。
4. 每条单独校验并反序列化；缺失必填字段、非正 rank、重复 rank、不定式重复或字段类型错误的条目记录警告并跳过，其余有效条目继续。重复不定式按整份输入判重，区分大小写；先出现的有效条目保留。
5. 所有新卡和卡组共用一次 TimeProvider 的 UTC 时间，新卡 DueAt 等于导入时刻。卡组和词卡通过一次 SaveChangesAsync 原子保存，不留下半批数据或空卡组。
6. 空数组或全无效数据不创建卡组；整个文件不是合法 JSON 数组或文件缺失时启动失败，不静默用样本替代正式词表。

7. 导入之后调用 LearningContentEnricher，只为 rank 与 infinitive 同时匹配的卡片补全空白学习字段，保留旧数据库已有内容。兼容旧版数据：已有自定义例句或中文时，不与另一句源例句的对应文本混配。此过程幂等，不修改排程、创建时间或复习记录。迁移仅新增五个可空文本列，原 Example 列继续使用。

**发音：** 所有 515 条提供朗读文本；504 条有词典音标（其中 21 条按组成词列示，词典省略前缀的记法保留并提示），其余 11 条提供已查证词典录音链接。共 24 条有录音链接。音标来源可能采用不同记音体系，不能当作统一标准化的连读音标。前端播放器留到前端任务；可使用 audioUrl 或浏览器 SpeechSynthesis 的可用 da-DK 语音，设备可能没有丹麦语语音。来源逐条记录在 docs/data/pronunciation-sources.json。

**资源与测试：** verbs.json 随构建和发布复制到 Data/，应用读取 ContentRootPath 下的文件，不读取开发者桌面文件。普通 API 测试通过 ApiFactory 关闭启动初始化；独立启动测试显式开启，验证空库迁移、完整数据导入及重复启动幂等性。


## 测试策略

算法用单元测试覆盖全部分支，接口用集成测试覆盖主要路径和错误码。所有测试在 CI 里自动运行。

**单元测试：`Sm2SchedulerTests` 和 `CardTests`**

- 新卡第一次答 Good：间隔 1 天，连续答对次数变为 1
- 第二次答对：间隔 6 天
- 第三次答对：间隔 = 6 × 难度系数，四舍五入
- 答 Again：次数归零、间隔 1 天、难度系数不变
- Easy、Good、Hard 对难度系数的影响分别为 +0.1、0、−0.14
- 连续答 Hard，难度系数停在 1.3

每种情况的具体期望值（共 8 行）写在 `TASKS.md` 的 “SM-2 test cases” 表里，是我手算的，测试必须用这些值。`CardTests` 检查新卡在导入时刻到期、`ApplySchedule` 后四个字段正确、`IsDue` 在到期前一秒为假、到期时为真。

**每个任务都先写测试：** 先写测试并运行，确认它因为功能还没实现而失败，再写实现直到通过。

**服务测试：`ReviewServiceTests`**

- 提交复习后，单词卡状态更新，并新增一条复习记录
- 用 Testcontainers 启动临时 PostgreSQL 容器，每个测试前重置数据

**集成测试：`ApiTests`**，用 WebApplicationFactory 启动完整应用

- 固定卡组和词卡查询、搜索、学习字段返回；测试直接在临时数据库准备数据
- 已取消的新增、编辑、删除请求被拒绝且不会改变已有数据；OpenAPI 不暴露写入入口
- 待复习列表只返回到期的卡，并按时间排序
- 复习一张卡后，它从今天的待复习列表里消失
- 错误码：不合法的质量分或 limit 返回 400，不存在的卡组或复习目标返回 404，只读路径不支持的写入方法返回 405

**时间：** 测试里用 `FakeTimeProvider`（Microsoft.Extensions.TimeProvider.Testing 包）把“现在”固定下来，需要时快进几天，验证卡片按时重新出现。

## 开发计划

大约 6 个工作日，前 4 天完成后端，就已经是一个可以放上简历的项目。每天再拆成 2–4 个小任务，每个任务一个分支、一个 PR，细分和完成标准见 `TASKS.md`。

1. **第 1 天：项目搭建和词表查询**
   - 建解决方案、API 项目和测试项目，配好 GitHub Actions、EF Core、PostgreSQL 和 Docker Compose，生成第一个迁移
   - 完成标准：在接口文档页面里能查询固定卡组和词卡
2. **第 2 天：SM-2 算法**
   - 先写全部单元测试，再写 `IScheduler`、`Sm2Scheduler` 和 `Card.ApplySchedule`
   - 完成标准：测试策略里列出的算法测试全部通过
3. **第 3 天：复习流程**
   - 待复习列表和提交复习接口、`ReviewService`、集成测试
   - 完成标准：复习一张卡后，它按算法给出的日期重新出现
4. **第 4 天：种子数据和统计**
   - 导入动词表，完成统计接口
   - 完成标准：空数据库启动后自动出现卡组和单词卡，重复启动不重复导入
5. **第 5 天：前端**
   - 选卡组、翻卡片、点四个按钮、显示今日进度
   - 完成标准：不用接口文档页面，就能完成一轮复习
6. **第 6 天：部署和 README**
   - Dockerfile、可选的 Azure 部署（CI 已在第 1 天配好）
   - 完成标准：推送代码后测试自动通过；README 说明算法、架构和运行方法

## CI、部署与后续扩展

每次推送都自动构建和测试；云端部署使用 Bicep 管理资源，GitHub Actions 发布 React 到 Static Web Apps，并上传独立 .NET API 包到 App Service。

**CI（GitHub Actions）：** 推送和拉取请求时触发，依次运行 `dotnet restore`、`dotnet build`、`dotnet test`，任何一步失败就拦下。

**本地 Docker 一键运行（T6.1a）：**

- `docker compose up -d --build --wait` 启动 postgres、api、frontend。Compose 默认加载根目录 .env 的 POSTGRES_PASSWORD，应用容器内连接字符串指向 `postgres:5432`，不使用宿主机 localhost；不用在宿主机手动 export。
- PostgreSQL 17 继续使用原 `postgres-data` 卷；宿主机绑定 `127.0.0.1:5433`，API 绑定 `127.0.0.1:5051`，静态前端绑定 `127.0.0.1:5173`，避开已有服务。旧本机端口覆盖文件继续兼容，不创建另一份数据库卷。
- API Dockerfile 多阶段构建：SDK 还原/发布，ASP.NET Alpine 运行时以非 root 用户运行；Data/verbs.json 随发布复制。启动沿用现有自动迁移和幂等词表初始化，不增加数据库迁移或接口。
- 前端 Dockerfile 用 Node 26 构建现有依赖，然后 Nginx 提供 dist 静态文件；不使用 Vite 开发服务器。浏览器请求 `http://localhost:5051`，地址在构建时传入；本机前端 .env 不进入 Docker 构建上下文。
- 根和前端 .dockerignore 白名单分别限制需要的构建文件，排除本地密码、Git 历史、node_modules 和 bin/obj。数据库密码只从根 .env 注入服务环境，不写入 Dockerfile 或前端构建参数。
- depends_on + service_healthy 等待数据库就绪后再启动 API，API 健康后再启动前端；三个服务各有健康检查，restart: unless-stopped。API 在初始化完成后才监听，因此该启动阶段的 /health 可用于确认初始化已结束；它仍不持续探测数据库。
- API 使用 Development，以保留本地 Scalar 和现有精确 CORS 策略；仅绑定回环地址，此任务不是云端或公开部署。docker compose down 默认保留命名卷；再次 up 继续使用原数据。
- 先写只读集成检查 scripts/check-compose.mjs，在缺少应用服务时确认失败；随后验证所有容器健康、静态资源、API、词表、容器间连通和 CORS，并比较切换前后及重启后的数据指纹。宿主机源码开发前先停止应用容器，避免端口冲突。
- 官方参考：[Compose 启动顺序](https://docs.docker.com/compose/how-tos/startup-order/)、[ASP.NET Docker 多阶段构建](https://learn.microsoft.com/aspnet/core/host-and-deploy/docker/building-net-docker-images?view=aspnetcore-10.0)。

**部署（可选）：**

- `infra/main.bicep` 创建 Linux App Service Plan（限定 F1 / Free，关闭 Always On，不声明专用实例数量）、.NET 10 App Service、PostgreSQL 17 Flexible Server（默认 Standard_B1ms，32 GiB，7 天备份）及 ordkort 数据库。
- 数据库采用公网端点加防火墙：子模块读取 App Service 的可能出口 IP，按地址创建精确规则；不允许所有 Azure 服务或整个互联网。出口 IP 共享且可能变化；更换计划或重建时须更新并清理过时规则。
- 数据库密码为无默认值的安全参数，从终端环境变量读取；完整连接字符串以秘密写入 Key Vault，使用 SSL Mode=VerifyFull；App Service 的 ConnectionStrings__Default 保存 Key Vault 引用，不通过输出暴露密码或连接字符串。运行环境 Production，采用 Static Web App 精确来源 CORS 和现有启动迁移/词表初始化。
- Bicep 创建资源；GitHub Actions 上传仅含后端的 artifacts/publish ZIP，启动命令为 dotnet Ordkort.Api.dll；React 由 GitHub Actions 上传到 Static Web Apps。资源建立与代码发布分别处理。
- 当前只编写和本地验证模板，未创建云端资源；部署命令、费用/配额说明和验证边界见 [infra/README.md](../infra/README.md)。后续自动部署可使用 GitHub Actions OIDC，不在仓库里存密钥。

**后续扩展，按价值排序：**

1. 变位练习模式：给出不定式，输入过去时，系统判断对错
2. 用户账号，让每个人有自己的复习进度
3. 名词和形容词卡组
4. 每日提醒：提示今天有多少张卡待复习

**做完后的简历描述（按实际完成的内容调整）：**

> Ordkort – Danish vocabulary trainer. A C# / ASP.NET Core app for learning the 500 most common Danish verbs with spaced repetition. Implemented the SM-2 scheduling algorithm as a tested service, with EF Core and PostgreSQL for decks, cards and review history, xUnit unit and integration tests, and CI through GitHub Actions.


### 后端独立打包（T6.1b，T6.1l 更新）

`node scripts/publish-app.mjs` 只打包 Release 后端，输出 artifacts/publish，包含词表但不包含 React 或 wwwroot。后端不提供静态文件和页面回退；React 由 Static Web Apps 提供。

### Key Vault 秘密引用（T6.1e）

- 主模板创建 Standard Key Vault，启用 Azure RBAC、软删除、7 天保留及清除保护；公网 HTTPS 端点可达，秘密操作仍需身份和角色授权，不应用数据库出口 IP 规则。
- 数据库连接字符串保存为 database-connection 秘密；安全密码参数仍用于配置 PostgreSQL 账号及秘密内容。App Service 启用系统分配托管身份，在该保管库范围授予 Key Vault Secrets User 只读角色。
- 应用设置仅保存不带版本的 Key Vault 引用；平台解析后供 .NET GetConnectionString("Default") 使用，不新增 SDK 或修改业务 API/模型。设置依赖秘密、读取授权及数据库创建完成；RBAC 实际传播和引用解析须部署后验证。
- 角色分配需要部署者有相应授权权限。更换密码需要同步数据库和秘密；平台刷新有缓存。保管库删除后恢复、网站身份重建与旧角色清理见 infra/README.md。Key Vault 操作单独核对费用。
- 此任务只改模板和本地验证；没有创建云端资源。F1 免费规格调整见后续 T6.1f。


### App Service F1 免费规格（T6.1f）

主模板与参数文件均使用 F1，允许值仅包含 F1；Plan 层级为 Free，不声明专用实例 capacity，网站 alwaysOn=false。保留 .NET 10、HTTPS、健康检查路径、Key Vault 引用和数据库防火墙。F1 使用共享计算资源，每日有 CPU 配额，空闲后可卸载并产生冷启动；免费层健康检查不提供扩展实例故障切换。数据库仍为 Standard_B1ms，其免费资格/额度及 Key Vault 费用单独核对。当前仅修改本地模板，未更新任何云资源；实际地区/配额和部署行为需云端验证。


### Static Web Apps 前端与 GitHub 发布（T6.1i）

- Static Web Apps 使用 Free 规格，资源地区默认 eastus2（单独参数；SWA 不支持 northeurope，当前订阅的 westeurope 不接受新资源），不改变已有 App Service、PostgreSQL、Key Vault 的名称或地区。Bicep 创建静态站点，输出 frontendName/frontendUrl；不保存 GitHub PAT 或部署令牌、不自动生成第二份工作流。
- GitHub 仓库中的 frontend-deploy.yml 在 main 前端修改或手动触发时，用 Node 26 执行 npm ci、lint、build，然后上传 frontend/dist。api_location 留空，前端直接访问独立 API；不使用需要 Standard 的 App Service 后端关联。不发布 PR 预览域名。
- GitHub Variable VITE_API_URL 是后端 HTTPS 根地址（不带 /api）；构建前校验协议和路径。前端经 OIDC 登录后在工作流运行时读取 SWA 发布令牌并屏蔽，不保存长期 GitHub Secret；前端及 Bicep 输出均不包含数据库凭据（详见 T6.1j）。
- 后端通过 Cors:FrontendOrigin 配置生产精确来源，Bicep 优先填入 frontendCustomDomain，未设置时用静态站点 defaultHostname（见 T6.1q）。只允许 GET/POST、Content-Type，不允许跨域凭据、通配符、HTTP、本机或任意其他静态站点。无配置时继续拒绝生产跨域；非法配置启动失败。CORS 是浏览器策略，不代替用户认证。
- publish-app.mjs 只构建后端并移除 wwwroot；GitHub 后端工作流使用同一个无参数命令。旧整合打包和后端页面托管已在 T6.1l 删除。
- frontend/public/staticwebapp.config.json 随 Vite 输出，支持页面导航回退，并排除 API/静态资源路径，避免缺失资源被改成 HTML。
- 当前只实现并本地验证迁移，未创建静态站点、配置 GitHub Secret/Variable、推送代码或修改线上服务。上线步骤见 infra/README.md；现有云端仍需实际迁移验证。


### 前后端 GitHub OIDC 发布（T6.1j）

- 保留 Static Web Apps 前端、App Service API、PostgreSQL 和 Key Vault 的拆分结构；frontend-deploy.yml 与 backend-deploy.yml 都使用 azure/login + GitHub id-token:write，不保存客户端密码或发布配置文件。
- Bicep 创建独立部署用用户分配托管身份，githubRepository 默认 bowl1/ordkort，只信任 main 分支和 AzureADTokenExchange audience；这是部署身份，不是网站读取秘密的运行身份。仅授予目标 API 应用范围 Website Contributor 和目标 SWA 范围 Contributor，不直接授予数据库/Key Vault 或订阅级权限。
- 前端官方上传动作仍需 SWA apiKey；OIDC 登录后按需读取、add-mask 屏蔽并仅在当前 job 传递，移除对长期 GitHub Secret 的依赖。不把该上传接口描述成直接接受 Entra OIDC token。
- 后端工作流在构建、测试和 API-only 打包成功后才登录并上传 ZIP。部署工作流不运行 Bicep、不需要数据库密码。首次身份/角色配置由本地有权人员执行基础设施部署。
- 公开 client/tenant/subscription IDs 与资源名称作为 GitHub Variables；实际信任、权限传播、OIDC 交换和发布需要云端验证。本次仅完成本地代码与检查，不操作远程。


### 仅从 GitHub 发布应用（T6.1k）

删除本机手动上传后端的 deploy-azure.sh 及其专用模拟测试 check-deploy-script.mjs。前后端应用发布入口统一为 GitHub Actions 的 frontend-deploy.yml / backend-deploy.yml，均通过 OIDC 登录；可推送到 main 自动触发，或在 GitHub 上手动运行工作流。本机保留 publish-app.mjs 供构建验证和后端工作流使用，它不连接 Azure。Bicep 本地命令仅用于资源初始化或变更，不上传应用。没有删除云资源、数据、OIDC 工作流或本地 Compose，也没有改变业务 API、模型或静态托管兼容代码。

### 删除整合托管（T6.1l）

删除后端静态文件中间件和 React 页面回退；即使目录中存在 index.html 或 assets，页面及静态资源请求仍返回 404 ProblemDetails。测试先验证旧实现返回 200 而失败，再删除实现。前端仍独立部署到 Static Web Apps，业务 API、CORS 和本地 Compose 不变。

### 基础设施 PR 预览（T6.1m）

infra-preview.yml 监听面向 main 的基础设施 PR。所有 PR 只使用固定命令编译 Bicep/参数，不执行仓库脚本；本仓库分支 PR 额外以独立 preview 身份登录，执行 ProviderNoRbac what-if，绝不执行 deployment create。fork PR 不登录 Azure、不评论，现有 CI 继续执行。

PR 身份的 subject 为 repo:${githubOidcRepository}:pull_request，与 main 发布身份分开。资源组范围自定义角色包含 */read、Microsoft.Resources/deployments/whatIf/action 和 validate/action，dataActions 为空；Reader 单独不足以调用预览接口。不授予资源写入、角色分配、数据库登录、Key Vault 秘密值读取或 SWA 令牌读取权限。信任边界为本仓库 PR/可写分支成员；该身份不是隔离恶意仓库维护者的机制。

预览只使用 PreviewOnly-NotARealPassword123! 占位密码，不读取真实密码。结果使用 ResourceIdOnly，评论只列出资源 ID 和 changeType（最多 100 条），不发布属性值、原始 JSON 或 artifact。独立评论 job 只有 pull-requests:write，不登录 Azure或检出 PR；更新机器人标记评论并显示提交 SHA、运行链接。失败时发布失败状态，不伪装成无变化。

此预览辅助 review，不能证明正式部署一定成功：ProviderNoRbac 不验证部署权限，占位参数与真实参数不同，默认值/reference 噪声和未展开模块仍可能存在。首次使用需本机部署 Bicep 创建身份/自定义角色，再配置 AZURE_PREVIEW_CLIENT_ID；还需 GitHub 允许工作流写 PR 评论。本次仅本地验证，不执行这些云端操作。

### 永久 ID OIDC subject 修复（T6.1n）

实际 GitHub 日志确认仓库使用永久 ID 格式：repo:bowl1@174901566/ordkort@1478651204。模板通过 githubRepository、githubOwnerId、githubRepositoryId 构造 githubOidcRepository，main 发布和 PR 预览分别追加原有后缀。旧格式与 token 不一致导致 AADSTS700213；修复只更新精确信任字符串，不扩大角色或分支权限，不重建托管身份。需重新部署 Bicep 更新 Azure 联合凭据后再重跑；本地检查不能证明云端已更新。

### SWA 地区一致性（T6.1o）

现有静态站点在 eastus2，模板默认值和 main.bicepparam 均明确使用 eastus2。原本地区修改仅在本地未提交，GitHub 仍使用 westeurope 导致 InvalidResourceLocation。将地区配置纳入版本控制，不改资源名称、不重建资源；编译检查验证模板与实际参数一致。

### CORS 启动校验时机（T6.1p）

生产来源校验紧接 builder.Build()，在数据库初始化和 HTTP 管线启动前执行，读取宿主最终配置。AddCors 回调仅注册策略，不再抛出配置校验异常，避免延迟选项创建失败与测试宿主释放竞争、掩盖原始异常。非法来源仍以相同 InvalidOperationException 和明确信息拒绝启动；测试验证此时尚未创建 CORS 选项。不改变允许的来源、方法、请求头或凭据规则。

### 前端自定义域名与 CORS（T6.1q）

前端对外使用 learn-danish.bowen-dev.dk。该域名最初只在 Portal 中添加，后端 Cors__FrontendOrigin 仍是静态站点默认域名，浏览器从自定义域名请求 API 时缺少 Access-Control-Allow-Origin 而被拦截。

- Bicep 新增 frontendCustomDomain 参数（默认空，main.bicepparam 设为 learn-danish.bowen-dev.dk）和条件资源 staticSites/customDomains（cname-delegation），把域名纳入模板管理；DNS CNAME 由域名服务商维护。
- Cors__FrontendOrigin 与 frontendUrl 输出使用同一个 frontendHostname：有自定义域名用它，否则用 defaultHostname。
- 后端仍只允许一个精确 HTTPS 来源，C# 代码与 CORS 测试不变。设置自定义域名后默认域名打开的页面无法调用 API；同时允许多个来源需改代码，属于另一项设计变更。
- 改动只影响 App Service 应用设置和域名资源；部署前 what-if 确认无资源删除或重建。

### 数据库托管身份 Entra 认证（T6.1r，替代旧密码/Key Vault 运行配置）

唯一新增包 Azure.Identity。DatabaseConnection 创建由 DI 释放的单例 NpgsqlDataSource；本地默认 Password 保留 Docker/Testcontainers。ManagedIdentity 模式要求 Host、Database、Username、VerifyFull 且禁止密码或 Passfile；只用 App Service 系统身份，不回退 Azure CLI/环境账号。Npgsql 异步密码回调每次创建物理连接时向同一 ManagedIdentityCredential 请求 PostgreSQL 专用 scope 的有效令牌，Azure SDK 缓存/刷新；令牌、错误中的连接信息不输出日志。取消和认证失败直接传播，不降级密码模式。不改业务 API/数据模型。

Bicep 不再接收 postgresPassword、重设管理员密码、创建数据库秘密或声明网站读 Key Vault 的授权。保留现有 Key Vault 资源；增量部署也不会删除历史秘密/授权。管理员用户通过 Object ID/name 参数配置，不把网站、发布或预览身份设为数据库管理员。主模板/参数最终默认 entraOnly；现有部署首次必须显式 prepare，避免提前中断连接。

三阶段：prepare 开启 Entra 和旧密码，保留网站旧连接引用；人工用 Entra 管理员在 postgres 注册 ordkort_app 到网站 principalId，再在 ordkort 转移四张应用表并授予 CONNECT/public USAGE/CREATE；发布新代码后 managedIdentity 切换到无密码连接字符串而暂留旧认证；验证查询、复习、迁移和新物理连接后 entraOnly 禁用密码。SQL 包含事务、重复授权不改数据，只触及已知应用对象；身份注册角色已存在则报错并要求核对映射。旧表所有者可能需在过渡期最后一次使用原密码完成所有权转移，不把旧密码带进新代码或 GitHub。

保留启动迁移意味着网站拥有应用表 DDL 权限（不是最小 CRUD 账号，也不是服务器管理员）；Identity 序列随表归属转移。四张表以外对象不转移；未来迁移由网站角色创建新对象。应用角色不获得 CREATEROLE/CREATEDB/Entra admin。防火墙与 VerifyFull 保持不变，Entra 登录不代替网络控制。数据库/Key Vault 不删除，确认实际迁移成功后单独清理旧秘密和授权。

PR 编译使用虚构管理员标识，真实 what-if 使用公开 Repository Variables：POSTGRES_ENTRA_ADMIN_OBJECT_ID、POSTGRES_ENTRA_ADMIN_NAME、DATABASE_AUTH_STAGE；不需要密码占位或真实令牌。旧 T6.1e/部署记录是历史实现，以本节及 infra/README.md 当前迁移步骤为准。

测试覆盖配置、scope、新令牌调用、取消，以及真实本地 PostgreSQL 授权幂等、现有数据保留、非应用表隔离、启动迁移和序列写入。Entra 扩展/托管身份仅 Azure 提供，本地不伪造其成功；真实云端认证、网络和授权传播需分阶段验证。启用 Entra 可能重启服务器。

### PostgreSQL 管理更新串行化（T6.1s）

Entra 迁移部署出现 ServerIsBusy，失败发生在 app-outbound 防火墙规则写入。模板将同一服务器的写入按服务器→Entra 管理员→数据库→防火墙模块排序，并对规则循环使用 batchSize(1)。只改变部署顺序，不改 IP、规则名、资源名或认证阶段。编译检查验证依赖和 ARM copy 的 serial/batchSize=1。无法阻止 Portal/其他部署同时操作；仍忙时应等服务器 Ready 并确认没有其他更新，再保持原阶段重试。
