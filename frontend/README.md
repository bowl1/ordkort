# Ordkort 前端

React + Vite + TypeScript。显示固定卡组和待复习数量，点击“开始复习 / 查看复习”进入翻卡练习。支持加载、空列表、错误重试和窄屏布局。

## 本地运行

需要 Node.js 20.19+（20 系列）或 22.12+；本次使用 Node 26 验证。版本要求见 [Vite 官方指南](https://vite.dev/guide/)。

先按仓库根目录 README 配置并启动 PostgreSQL 和 API，然后在另一个终端执行：

```bash
cd frontend
npm ci
npm run dev
```

打开 http://localhost:5173。开发端口固定为 5173；若被占用，Vite 会报错，不会切换到后端未允许的端口。

默认 API 地址是 http://localhost:5000。如需修改，复制 `.env.example` 为 `.env`，设置 `VITE_API_URL` 并重启 Vite。`VITE_` 配置会进入浏览器，不能放秘密。

如果本机 5000 已被其他服务占用，可使用配对的临时配置：

```bash
# 从仓库根目录运行 API，继续使用已配置的数据库连接字符串
dotnet run --project src/Ordkort.Api -- --urls http://localhost:5051

# 另一个终端，在 frontend/ 中运行
VITE_API_URL=http://localhost:5051 npm run dev
```

后端仅在 Development 允许来源 http://localhost:5173，支持 GET 和复习用的 JSON POST，不开放其他来源或携带凭据的跨域请求。

## 主要文件

- `src/api/config.ts`：所有接口共用的 API 地址。
- `src/api/decks.ts`：Deck 类型和获取卡组的 fetch 函数。
- `src/api/cards.ts`：词卡类型、每批取 20 张到期卡、提交评分。
- `src/components/ReviewScreen.tsx`：翻面、评分、快捷键、提交保护和多批复习。
- `src/App.tsx`：useEffect 发起请求，useState 保存结果及加载状态；AbortController 取消旧请求，重试按钮重新加载。
- `src/App.css` / `src/index.css`：卡组布局、窄屏样式与基础样式；不依赖外部字体或图片。
- `src/main.tsx`：把 React 应用挂载到页面。
- `vite.config.ts`：React 插件和开发服务器端口。

使用官方 react-ts 模板的 React、Vite、TypeScript 和 Oxlint，不增加组件库、路由库、状态库或测试框架。

## 复习操作

1. 点击卡组的复习按钮，先看不定式，回想意思与变位。
2. 点击“翻面查看答案”，核对释义、变位、例句、用法和音标。
3. 点击 Again / Hard / Good / Easy，或按键盘 1 / 2 / 3 / 4（发送分数分别为 1 / 3 / 4 / 5）。
4. 成功保存后切到下一张正面。一批结束会继续获取，后端确实没有到期卡时才显示完成。
5. 返回卡组会重新读取待复习数量；刷新页面会回到卡组列表。

保存期间按钮禁用。保存失败或结果无法确认时保留词卡，点击“重新同步词卡”重新读取后继续，不自动重发评分。主动关闭页面仍可能留下已成功保存的复习，不要把关闭页面当作撤销。本轮计数只反映该页面确认成功的提交。

## 检查

```bash
npm run build
npm run lint
```

页面人工检查：后端运行时确认卡组及数量；停止后端并重新加载确认失败提示；恢复后端后点“重新加载”；空数据库且关闭 SeedData 时确认空列表；窄屏确认没有横向溢出。不要清空真实学习数据库进行测试。`npm run preview` 只预览构建文件，默认预览来源不在开发 CORS 白名单内。


复习页人工检查：正面不泄露答案；翻面显示学习字段；鼠标评分和快捷键 1–4 分别生效；长按和快速连点只提交一次；保存失败保留当前卡并能重新同步；超过 20 张继续取下一批；空组显示完成；返回后数量更新；手机宽度无溢出。浏览器检查必须实际操作，不能用 HTTP 联调替代。
