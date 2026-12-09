# Folder Batch 执行调用说明

Batch 启动 AutoTestingDriver 之后，执行记录写在 `T_FOLDER_BATCH_EXECUTION`。  
本文说明 Batch 模式（`command=-BatchFold`）下 **Web 与 Driver 的协作**，以及 Driver 进程内的完整执行生命周期。

单独跑一个 Folder 走 `/MarsEngine/folder-runtimes/{executionId}`，`BATCH_ITEM_ID` 为 `NULL`，不使用本文的接口。

接口挂在 `callBackServer` 上，路径以 `/MarsEngine` 开头，不检查浏览器登录会话。

相关实现：

- Web：`MarsFolderStoryboardController.GetStoryboardListByFoldList`
- Web：`MarsFolderBatchController.BatchFolderStatusUpdate`
- Web：`FolderBatchTrackingService.UpdateBatchFolderStatus`
- Driver：`Program.RunBatchFold` / `ExecuteBatchFoldItemViaRunFold` / `RunFold(fromBatch:true)` / `StoryboardExecute.ExecuteTest`
- Driver 参数：`MarsBatchFoldURLPara`（`SystemUtil/MarsParametersOp.cs`）

---

## 1. 启动前 Web 已经写入的行

用户发起 Folder Batch 时，Web 先建批次，再打开 Driver。

| 表 | 内容 |
|----|------|
| `T_FOLDER_BATCH` | 批次头，`BATCH_ID` |
| `T_FOLDER_BATCH_ITEM` | 每个 Folder 一条，`BATCH_ITEM_ID` |
| `T_FOLDER_BATCH_EXECUTION` | 每个 Folder 一条执行行，`BATCH_ITEM_ID` 指向对应 item，`STATUS=Pending` |

Driver 不负责插入这些行。`batchFolderStatusUpdate` 只更新该 `batchId` + `folderId` 最新一条执行行。找不到行时返回 `400`。

---

## 2. 启动 Driver

Web 打开 ClickOnce 地址，把 `BatchId`、`FoldList`、`callBackServer` 等交给 Driver。查询串示例：

```text
/MARSENGINE/Mars.AutoTestingDriver.application
  ?userName=admin
  &uuid=ed9ed806-b686-4200-91e6-e8d6404a1038
  &command=-BatchFold
  &FoldList=(1000005)
  &app=1000073
  &Mode=Compare
  &Continue=True
  &IgnoreError=True
  &currentDB=GEN_MARS_5
  &callBackServer=localhost:5173
  &BatchId=4
```

`FoldList` 是括号包住的 Folder Id 列表。`callBackServer` 是后面所有 HTTP 调用的基址，例如 `http://localhost:5173/`。

对应的进程启动参数：

```text
admin -BatchFold -FoldList "(1000005)" -App 1000073 -Mode Compare -Continue True -IgnoreError True -CurrentDB GEN_MARS_5 -CallBackServer localhost:5173 -Uuid ed9ed806-b686-4200-91e6-e8d6404a1038
```

| 参数 | 是否必需 | Driver 是否已解析 | 说明 |
|------|----------|-------------------|------|
| `userName` | 是 | 是 | MARS 账号 |
| `uuid` | 是 | 是 | Web 会话；Storyboard 步骤回调的 `sessionId` |
| `command=-BatchFold` | 是 | 是 | 模式分流关键字 |
| `FoldList` | 是 | 是 | `(id1,id2,...)` |
| `app` | 是 | 是 | 应用 Id |
| `Mode` | 否 | 是 | 缺省 `Base`；可为 `Compare` |
| `Continue` | 否 | 是 | 传入每个 Folder 的 `ExecuteTest` |
| `IgnoreError` | 否 | 是 | 传入每个 Folder 的 `ExecuteTest` |
| `currentDB` | 是 | 是 | 库短名 |
| `callBackServer` | 是 | 是 | API / 回调基址 |
| `BatchId` | Web 侧必需 | 是 | 回写 `batchFolderStatusUpdate` 时必须放在请求体 |

---

## 3. 总体调用顺序（Web ↔ Driver）

```text
Web 创建批次和 Pending 执行行
        |
        v
Driver 启动（-BatchFold + FoldList + callBackServer [+ BatchId]）
        |
        v
[Driver] 解析参数 / 解析 API base / 设置 Storyboard 回调 URL
        |
        v
GET /MarsEngine/StoryboardListByFoldList
        |
        v
对返回列表中的每个 Folder（保持 FoldList 顺序）：
    POST /MarsEngine/batchFolderStatusUpdate   status=start     ← RunFold 开始（或准备失败时 OutsideRunFold）
    跑该 Folder 的 Storyboard（RunFold → ExecuteTest）
        ├─ 步骤回调  Storyboard/UpdateStoryboardStatus
        └─ SB 状态   StoryBoard/UpdateStoryboardExecuteStatus
    POST /MarsEngine/batchFolderStatusUpdate   status=end       ← RunFold finally（带 result）
        |
        v
[Driver] 汇总 success/failed，进程退出
```

说明：

- **步骤 / Storyboard 状态**仍然走原有回调，**不写** `T_FOLDER_BATCH_EXECUTION`。
- **Folder 级**执行行（Pending → Running → Passed/Failed/...）靠 `batchFolderStatusUpdate`；Web 建批次时已插入 Pending 行，Driver 的 `start`/`end` 更新该行。

---

## 4. Driver 执行生命周期（BatchFold）

对应代码：`Program.Main` → `RunBatchFold` → 循环 `ExecuteBatchFoldItemViaRunFold` → `RunFold(fromBatch:true)` → `StoryboardExecute.ExecuteTest`。

### 4.1 进程入口与模式分流

| 阶段 | 行为 |
|------|------|
| ClickOnce / 命令行启动 | `Main` 读激活 URI 或 `args` |
| 公共前置 | 账号、Monitor、配置、DB 初始化等（与其它模式共用） |
| 模式分流 | 若 `command=-BatchFold`（或 cmdline `-BatchFold`），**先于** Storyboard 参数组合解析，进入 Batch 路径 |
| 解析 | `TryParseBatchFoldFromURI` / `BuildBatchFoldInfoFromArgs` → `MarsBatchFoldURLPara`；失败则退出 |

### 4.2 解析 API 基址与回调

`RunBatchFold` 内：

1. `new MarsRESTfulApiClient(currentDB)`
2. `ResolveBatchFoldApiBaseUrl`：优先 `callBackServer`，否则配置里的 EngineSvc URL  
   - 无 scheme 时补 `http://`；保证以 `/` 结尾
3. 写回 `restClient.webURLPreFix` / `MarsRESTfulApiClient.setWebURLPrefix`
4. 设置全局回调（本 Batch 会话共用同一 `uuid`）：

| 全局变量 | URL |
|----------|-----|
| `MarsGlobarVar.MARS_WEB_HOST` | `{apiBase}Storyboard/UpdateStoryboardStatus?sessionId={uuid}` |
| `MarsGlobarVar.MARS_WEB_STORYSTATUS_CALLBACK` | `{apiBase}StoryBoard/UpdateStoryboardExecuteStatus?` |

### 4.3 解析要跑的 Storyboard 列表

```http
GET /MarsEngine/StoryboardListByFoldList?foldList=%281000005%29&currentDBIdx=GEN_MARS_5
```

| 参数 | 位置 | 必填 | 说明 |
|------|------|------|------|
| `foldList` | query | 是 | `(1000005)` 或 `1000005`，顺序保持不变 |
| `currentDBIdx` | query | 是 | 数据库短名，如 `GEN_MARS_5` |

- 返回顺序与 `foldList` 一致。
- 关联键：`T_STORYBOARD_SUMMARY.FOLDTAG`。
- `FoldStoryboardId == 0`：该 Folder **无关联 Storyboard**，本项记失败，并 OutsideRunFold 调 `start` + `end`（`result=PrepareFailed`）。
- API 失败：Driver 弹错并退出 `exit_code_ExeBatchFold_Failed`（`-0x23`）。

### 4.4 校验 Batch 级 App / Mode

- `app` 必填；为空则整批失败退出。
- `Mode` 缺省 `Base`。
- 随后进入 Folder 循环；**不会**因单个 Folder 失败而中止整批（见 4.6）。

### 4.5 单个 Folder 生命周期（循环体）

对 `storyboardList[i]`：

```text
BEGIN item (foldId, FoldStoryboardId)
    |
    +-- FoldStoryboardId <= 0 ?
    |       记失败 → 下一 Folder
    |
    v
ExecuteBatchFoldItemViaRunFold
    |
    +-- TryResolveFoldStoryboardName(storyboardId)   // detail API 取名称
    |
    +-- 组装 MarsFoldURLPara（与单条 -Fold 同形）
    |       userName/uuid/app/mode/Continue/IgnoreError/currentDB/callBackServer
    |       storyBoardId / storyBoardName
    |
    v
POST batchFolderStatusUpdate  status=start   （RunFold 开始）
    body: batchId, folderId, storyboardId, currentDBIdx, message=start
    |
    v
RunFold(foldInfo, fromBatch: true)
    |
    +-- StartMessageCenter（失败仅记日志）
    +-- 再确认 apiBase / 回调 URL（同 uuid）
    +-- getKeywordMappingInfo（失败不阻断）
    +-- ValidateFoldStoryboardFirstStepIsLogin
    |       失败 → PrepareFailed + end（fromBatch 不弹框）
    |
    +-- StoryboardExecute.ExecuteTest(...)
    |       Continue / IgnoreError = Batch 级参数
    |       执行中持续回调：
    |         • UpdateStoryboardStatus          （步骤）
    |         • UpdateStoryboardExecuteStatus   （Storyboard 执行态）
    |
    +-- 成功 → exit_code_ExeFold_Ok / result=Passed
    +-- 失败 → exit_code_ExeFold_Failed / result=Failed
    |       IgnoreError=False：中断该 Fold SB，返回 Batch 循环
    |       IgnoreError=True：SB 内跳过失败步骤尽量跑完（由 ExecuteTest 语义决定）
    |
    v
POST batchFolderStatusUpdate  status=end   （RunFold finally）
    body: batchId, folderId, result=Passed|Failed|PrepareFailed|...,
          storyboardId, message/errorMessage?
    |
    v
Batch 循环：无论本项成败 → 下一项 Folder
END item
```

### 4.6 Continue / IgnoreError（Batch 语义）

| 参数 | 作用范围 | 行为 |
|------|----------|------|
| `IgnoreError=False` | 单个 Folder 的 Storyboard | 步骤失败则中断该 Fold SB；**Batch 仍继续下一 Folder** |
| `IgnoreError=True` | 单个 Folder 的 Storyboard | 步骤失败尽量跳过并继续该 SB |
| `Continue` | 传入 `ExecuteTest` | 与单条 Fold / `-S` 路径一致 |

整批策略：任一 Folder 失败 **不中止** Batch；循环结束后若 `failCount > 0`，进程以 `exit_code_ExeBatchFold_Failed` 退出。

### 4.7 批次结束与退出码

| 条件 | 退出码 | 常量 |
|------|--------|------|
| 全部 Folder 成功 | `0x23` | `exit_code_ExeBatchFold_Ok` |
| 任一项失败 / API 失败 / 参数失败 / 未处理异常 | `-0x23` | `exit_code_ExeBatchFold_Failed` |
| URL/参数格式非法 | 参数格式错误码 | `exit_code_error_paraFormat` |

结束时日志汇总：`success` / `failed` / `failedFoldIds`。

---

## 5. 回写 Folder 执行状态（Web API）

每个 Folder 开始时调一次 `start`，结束时调一次 `end`。

```http
POST /MarsEngine/batchFolderStatusUpdate
Content-Type: application/json
```

### 5.1 start

Folder 开始执行时调用。命中最新执行行后：

- `T_FOLDER_BATCH_EXECUTION.STATUS = Running`
- 写入 `STARTED_AT`（已有值则不覆盖）
- 带上的 `storyboardId`、`storyboardRunId`、`markId` 会写入同一行
- 批次头 `T_FOLDER_BATCH.STATUS` 汇总为 `Running`

```json
{
  "currentDBIdx": "GEN_MARS_5",
  "batchId": 4,
  "folderId": 1000005,
  "status": "start",
  "storyboardId": 1122806,
  "message": "start"
}
```

成功：

```json
{
  "batchId": 4,
  "folderId": 1000005,
  "phase": "start",
  "status": "Running"
}
```

### 5.2 end

Folder 结束时调用。命中同一条最新执行行后：

- 写入 `ENDED_AT`
- `STARTED_AT` 若仍为空则补上
- `result` 写入 `STATUS`
- 批次头按本轮各 Folder 的状态汇总为 `Running`、`Completed`、`CompletedWithErrors` 或 `Failed`

```json
{
  "currentDBIdx": "GEN_MARS_5",
  "batchId": 4,
  "folderId": 1000005,
  "status": "end",
  "result": "Passed",
  "storyboardId": 1122806,
  "storyboardRunId": 9001,
  "markId": 18142300000000000,
  "message": "OK",
  "errorMessage": null
}
```

`result` 允许：`Passed`、`Failed`、`PrepareFailed`、`Skipped`、`Cancelled`。

| 请求 | 写入的 `STATUS` |
|------|-----------------|
| `result` 有值 | 使用 `result` |
| 未传 `result`，且有 `errorMessage` | `Failed` |
| 未传 `result`，且没有 `errorMessage` | `Passed` |

成功时响应里的 `status` 是写入表的结果，不是 `end`：

```json
{
  "batchId": 4,
  "folderId": 1000005,
  "phase": "end",
  "status": "Passed"
}
```

### 5.3 字段

| 字段 | 必填 | 说明 |
|------|------|------|
| `currentDBIdx` | 是 | 数据库短名 |
| `batchId` | 是 | 启动 URL 中的 `BatchId` |
| `folderId` | 是 | 当前 Folder |
| `status` | 是 | `start` 或 `end` |
| `result` | end 时可选 | 写入执行行的终态 |
| `message` | 否 | `LAST_MESSAGE` |
| `errorMessage` | 否 | `ERROR_MESSAGE`；end 时未给 `result` 则记为 `Failed` |
| `storyboardId` | 否 | 本次 Storyboard |
| `storyboardRunId` | 否 | Storyboard 运行号 |
| `markId` | 否 | 测试报告 Mark |

### 5.4 失败

HTTP `400`，正文 `{ "code", "message" }`。

| code | 原因 |
|------|------|
| `INVALID_BATCH_FOLDER_STATUS` | 缺少 `currentDBIdx`、`batchId` 或 `folderId` |
| `BATCH_FOLDER_STATUS_UPDATE_FAILED` | `status` 不是 `start`/`end`，没有对应执行行，或 `result` 不是允许的终态 |

### 5.5 Driver 侧 `result` 映射建议

| Driver 场景 | 建议 `result` |
|-------------|---------------|
| `FoldStoryboardId == 0` / 解析 SB 名失败 / 首步非 Login | `PrepareFailed` |
| `RunFold` / `ExecuteTest` 成功 | `Passed` |
| `ExecuteTest` 失败 / 异常 | `Failed` |
| 用户或上层取消（若后续支持） | `Cancelled` |
| 明确跳过（若后续支持） | `Skipped` |

---

## 6. 当前 Driver 已实现

1. ClickOnce / 命令行识别 `-BatchFold` 并解析 `MarsBatchFoldURLPara`（含 **`BatchId`**）
2. 解析 `callBackServer` → API base
3. `GET /MarsEngine/StoryboardListByFoldList`
4. 按 Folder 顺序循环：解析 SB 名 → `RunFold(fromBatch)` → `ExecuteTest`
5. Storyboard 步骤 / 执行状态回调：
   - `{callBackServer}Storyboard/UpdateStoryboardStatus?sessionId={uuid}`
   - `{callBackServer}StoryBoard/UpdateStoryboardExecuteStatus?`
6. **`RunFold` 开始**调用 `batchFolderStatusUpdate` `status=start`（Pending→Running）
7. **`RunFold` finally**调用 `batchFolderStatusUpdate` `status=end`（带 `result`）
8. `FoldStoryboardId=0` / SB 名解析失败：OutsideRunFold 回写 `PrepareFailed`
9. 单 Folder 失败不中止整批；结束汇总退出码

实现入口：`MarsRESTfulApiClient.BatchFolderStatusUpdate`、`Program.NotifyBatchFolderStatus`。

---

## 7. 生命周期对照表（简表）

| # | 阶段 | 谁 | Web/API 或副作用 |
|---|------|----|------------------|
| 0 | 建批次 / Pending 行 | Web | `T_FOLDER_BATCH*` 插入 |
| 1 | 启动 Driver | Web | ClickOnce / 进程参数 |
| 2 | 解析 Batch 参数（含 BatchId） | Driver | 内存 `MarsBatchFoldURLPara` |
| 3 | 设 API base + SB 回调 | Driver | 全局 `MarsGlobarVar` |
| 4 | 拉 Folder→SB 映射 | Driver | `GET StoryboardListByFoldList` |
| 5 | Folder start | Driver→Web | `POST batchFolderStatusUpdate` `start` |
| 6 | 跑 Storyboard | Driver | `ExecuteTest` + 步骤/SB 回调 |
| 7 | Folder end | Driver→Web | `POST batchFolderStatusUpdate` `end` |
| 8 | 下一项 / 汇总退出 | Driver | 退出码 `0x23` / `-0x23` |
