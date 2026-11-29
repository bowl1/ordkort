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
