# 动词数据来源与整理记录

## 原始词表

- 用户提供：[原始词表 PDF](data/verblist.pdf)（原文件名 `verblist copy.pdf`），13 页；PDF 元数据作者 Anders Basby，日期 2012-01-25。
- SHA-256：`be9e74ebfebab5626421e16a3e38daa81d2d9fc76cf83599e68d982d352d7fb3`。
- 标题写 500，但按不定式列重建跨行单元格后，实际有 **515 个不同词条**，不是 500。各页数量：43、43、41、42、42、41、41、43、42、40、43、43、11。
- 保留所有原条目及顺序，包括 `bevæge sig`、`koncentrere sig` 等反身形式，以及 `hænge, (tr).` / `hænge (intr).` 两个独立条目。不得去掉标记后合并。
- 原 PDF 未附再分发许可。此记录不声称拥有原词表版权或已获公开再分发授权；原 PDF 按用户要求以 `docs/data/verblist.pdf` 原样加入仓库。

## 文件与转换

- 运行时文件：[verbs.json](../src/Ordkort.Api/Data/verbs.json)。共 515 条，rank 为连续的原表顺序编号，不是真实词频排名。
- 额外来源列：[verblist-source.json](data/verblist-source.json)。每条记录页码、原现在完成时、过去完成时、命令式、变位分类及释义参考链接，方便核对。
- 提取使用 PDF 文本坐标重建列，将单元格上/下半行关联到最接近的不定式行；`koncentrere sig` 的两行合并为同一条目。只处理排版断行和空白，不根据词典自动替换原词形。
- `pastParticiple` 由原现在完成时去除前面的 `har`、`er` 或 `har / er` 得到。例如 `har / er gået` → `gået`。原助动词在来源文件中保留。
- 数据库和 API 的 `FrequencyRank` / `frequencyRank` 名称保持兼容，但当前值仅表示源列表顺序；文档及代码注释已明确此语义。
- 卡组按 100 个编号一个区间；第六组名称是 `Common verbs 501–600`，当前仅有 15 张卡，不补造其他条目。

## 释义参考与署名

核对日期：2026-11-29。释义是面向词卡的简短学习提示，不是穷尽所有语义的词典条目。中文由助手结合选定词义翻译编写，不声称是 PDF 原译文，也不是经母语教师审定的教材。

- 英文词义和变位主要参考 English Wiktionary contributors，通过 [Kaikki 的 Danish 数据](https://kaikki.org/dictionary/Danish/) 查询。数据由 [Wiktextract](https://github.com/tatuylonen/wiktextract) 提取。下载的完整词典仅保存在临时目录，不作为运行依赖或打包进应用。
- 参考条目链接逐词记录在来源 JSON 中，Wiktionary 页面历史可查看贡献者。释义经过选义、删减、改写及中译；相关 Wiktionary 衍生释义按 [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/) 署名与同方式共享，参见 [Wiktionary 版权说明](https://en.wiktionary.org/wiki/Wiktionary:Copyrights)。这不表示可为原 PDF 词表授予同样许可。
- 主词典未覆盖的 18 个词参考 [Den Danske Ordbog](https://ordnet.dk/ddo)：begrave、dominere、fastholde、fortjene、forudsætte、fremsætte、indeholde、indlede、kontrollere、nedlægge、nedsætte、opstille、overbevise、reagere、servere、udlevere、udløse、vaccinere。学习释义自行表述，不复制其例句或长释义。
- 短语按整体意义选义，例如 `forestille sig` 是“想象”，`stikke af` 是“逃跑”，`støde på` 是“遇到”，不照搬基本动词的第一个词义。

## 待人工校对的原文问题

以下保留原值，未在导入中静默修正。词典差异不是自动纠错依据；后续修改必须独立确认。

| rank / 页 | 词条 | 原表值或现象 | 校对提示 |
|---|---|---|---|
| 40 / 1 | bekræfte | `har bekræfted` | Wiktionary 词形为 bekræftet，原表过去完成时也写 bekræftet。 |
| 94 / 3 | erstatte | `havde erstatte` | 仅在来源附列中；现在完成时写 har erstattet。 |
| 110 / 3 | forbinde | `havde forfundet` | 仅在来源附列中；现在完成时写 har forbundet。 |
| 128 / 4 | formå | `har fomået` | 词典词形 formået；原表过去完成时也写 formået。 |
| 191 / 5 | hævde | `Hævdede` | 原过去时首字母大写，保留大小写。 |
| 224 / 6 | koncentrere sig | `koncentrede sig` | 词典基本动词过去时为 koncentrerede。 |
| 245 / 6 | lette | `havde / er lettet` | 过去完成时助动词组合需核对，仅在来源附列中。 |
| 288 / 7 | nøjes med | `har nøjedes` | 原现在完成时省略 med，过去完成时有 med。 |
| 290 / 7 | offentliggøre | `offentlig-gjort` | 原单元格内部断词连字符保留，词典拼作 offentliggjort。 |
| 341 / 9 | repræsentere | `repræsen-teret` | 原单元格内部断词连字符保留。 |
| 360 / 9 | sammenligne | `sammen-lignet` | 原单元格内部断词连字符保留。 |
| 428 / 11 | svigte | `har sviget` | 词典词形 svigtet；原表过去完成时也写 svigtet。 |
| 483 / 12 | udvide | `uvidede` | 词典过去时为 udvidede。 |
| 486 / 12 | understrege | `under-streger`、`under-streget` | 原单元格内部断词连字符保留。 |

抽查同时包括 være、gå、nøjes 等词的不规则形式。词典数据本身也可能有差异，例如某个下载词条把 overføre 的过去时列作 overførde；不能据此改写 PDF 的 overførte。

## 例句、用法与发音（T4.1a）

- 515 条全部新增 `example`（丹麦语）、`exampleZh`（中文）、`usage`（常用搭配）、`pronunciationText`（朗读文本）。例句和用法由助手为学习场景编写，并非原 PDF 内容或词典原例句，尚未经丹麦语教师逐条审校。原有词形、释义和编号均未改动。
- 504 条提供词典音标；11 条暂未获得可靠完整音标，保留 null 并提供 DDO 录音：afskaffe、fastsætte、fremlægge、fremsætte、nedlægge、nedsætte、omfatte、opfatte、udlevere、udnytte、udsætte。不自行猜写缺失音标。
- 音标参考 English Wiktionary contributors / Kaikki（署名及 CC BY-SA 4.0 如上）和 [Den Danske Ordbog](https://ordnet.dk/ddo)（Det Danske Sprog- og Litteraturselskab）。逐条来源、录音 URL 及组合方式见 [pronunciation-sources.json](data/pronunciation-sources.json)，核对日期 2026-11-29。词典音标保持原记音体系；DDO 的说明见 [发音帮助](https://ordnet.dk/ddo/hjaelp/udtale/)。
- 21 条短语使用各组成词的音标，以 ` + ` 分隔并在 usage 中说明；这不是整句连读音标。DDO 以 `[-…]` 省略前缀的音标也保留原样并附提示。学习者应结合完整朗读理解，不能把简略音标当成完整发音。
- 共 24 条提供实际词典录音 HTTPS 链接，只链接已查证资源，不将基本动词录音冒充整个短语，也不下载或打包录音。Wikimedia 录音的作者和许可需查看对应 Commons 文件页（由音频 URL 中的文件名定位）；词典来源链接一并保留。外部录音可用性由来源网站决定。
- 所有 515 条的 pronunciationText 去掉原表的及物／不及物标记，保留反身词和短语；DTO 给出 `pronunciationLanguage: "da-DK"`，供后续前端朗读。浏览器语音列表依赖设备，参见 [MDN getVoices](https://developer.mozilla.org/en-US/docs/Web/API/SpeechSynthesis/getVoices)。本任务没有播放器界面。
- 现有数据库启动后仅补空白学习字段，同时匹配编号与不定式，兼容旧版本留下的词卡；不覆盖已有内容或重置复习进度。例句与翻译必须配对，旧数据自定义任一半时不自动附上不同的另一半。T4.3 起应用只提供固定词表查询与复习，不再提供内容编辑接口。
