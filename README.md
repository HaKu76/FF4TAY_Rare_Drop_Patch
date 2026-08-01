# FF4 TAY 怪物稀有道具 100% 掉落补丁

Steam x86 版《FINAL FANTASY IV: THE AFTER YEARS》的独立补丁。应用后，所有基础掉落率大于 `0` 的怪物都会掉落其第 4 个（最稀有）道具槽。

- 基础掉落率为 `0` 的怪物仍然不会掉落物品。
- 不修改怪物、物品或文本资源。
- 兼容现有汉化补丁与 `FF4TAY_Battle_FPS_Patch`。
- 未知版本或未知补丁字节会被拒绝，不会强行写入。

## 使用方法

1. 关闭游戏。
2. 将 `FF4TAY_Rare_Drop_Patch.exe` 放到游戏根目录，与 `FF4A.exe` 同级。
3. 运行补丁程序，点击“应用补丁：稀有掉落 100%”。

首次应用时会创建 `FF4A.exe.rare-drop.bak`，其中保留应用前的完整 EXE（包括已有汉化与 FPS 修改）。如果同名备份已经存在，补丁器会先校验它，异常备份会阻止写入。“恢复本补丁”只还原本工具修改的 11 字节，不会覆盖其他补丁；安全备份会保留。

也可将 `Apply_Rare_Drop_Patch.bat` 放到游戏根目录或本项目子目录中，使用命令行菜单应用或恢复。BAT 同样执行版本、上下文与补丁状态校验。

## 补丁原理

Rare Band v2 的效果类型为 `4`、强度为 `15`，但该值是四档掉落的权重参数，并不是百分比。原版第 4 档概率为 `13/256`，Rare Band v2 约为 `22/256`；即使把强度改成 `100`，概率也只有约 `76/256`。

本补丁修改掉落结算函数（VA `0x00495AE0`）的一段连续指令：

| 文件偏移 | 原始字节 | 补丁字节 | 作用 |
|---|---|---|---|
| `0x952CD` | `0F 82 0A 01 00 00` | `90 90 90 90 90 90` | 对基础掉落率大于 0 的怪物绕过掉落失败分支 |
| `0x952D3` | `68 00 01 00 00` | `E9 68 00 00 00` | 直接选择怪物记录 `+0x38` 的第 4 个稀有槽 |

怪物基础掉落率为 `0` 的检查发生在补丁点之前，因此仍被保留。解包数据中共有 612 条怪物记录：317 条可掉落记录都具有有效的第 4 槽，另 295 条基础掉落率为 `0`，不会被错误赋予掉落。

补丁器以 PE 类型、文件长度、时间戳和补丁点前后代码签名识别已验证的 Steam x86 版本，不依赖整个文件的哈希，因此可以兼容只修改其他位置的汉化与 FPS 补丁。

## 构建与测试

发布的单文件程序需要安装 [.NET 9 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/9.0)。从源码构建则需要 .NET 9 SDK：

```powershell
dotnet publish src/FF4TAY_Rare_Drop_Patch.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

冒烟测试只在临时副本上操作，不会修改作为参数传入的游戏文件：

```powershell
dotnet run --project tests/PatcherSmokeTests/PatcherSmokeTests.csproj -- ..\FF4A.exe
```

## 已验证版本

- 文件名：`FF4A.exe`
- 文件长度：`2,550,784` 字节
- PE 架构：x86 (`0x014C`)
- PE 时间戳：`0x553FA9C5`
- 当前汉化 + FPS 环境的 SHA-256：`13CDB5269C30378B5B58182A2EE4110D0BE2A77D1C8203D31575016B8B3CFCD3`

SHA-256 只记录已验证样本，不作为唯一兼容条件。

## 许可

MIT
