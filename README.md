# Slay the Spire 2 Card Picker Mod

一个用于《杀戮尖塔 2》的本地 Mod。按下 **G** 打开选择面板，标记下一次要出现的卡牌、遗物或药水。

> 建议用于单人游戏或朋友之间的私下联机。联机时建议所有玩家安装相同版本的 Mod，避免奖励页、历史记录或同步表现不一致。

## 功能

### 卡牌

- 顶部“卡牌”标签页可搜索并标记卡牌。
- 可切换查看普通版和升级版卡牌。
- 再次点击已标记的同一张卡牌，会取消标记。
- 标记会在下一次可用的卡牌奖励或普通商店卡牌库存中生效。
- 商店中会替换第一个可购买卡牌槽位，并在商店生成时消耗该标记。
- 商店卡牌保留原槽位价格。

### 遗物

- 顶部“遗物”标签页可搜索并标记遗物。
- 再次点击已标记的同一件遗物，会取消标记。
- 标记会在下一次精英遗物奖励或普通商店遗物库存中生效。
- 商店中会替换第一个可购买遗物槽位，并在商店生成时消耗该标记。
- **宝箱遗物不会被修改。**

### 药水

- 顶部“药水”标签页可搜索并标记药水。
- 药水列表使用游戏内原版药水图标显示。
- 再次点击已标记的同一瓶药水，会取消标记。
- 标记药水会在下一次普通战斗、精英战斗奖励或普通商店药水库存中生效。
- 商店中会替换第一个可购买药水槽位，并在商店生成时消耗该标记。
- **事件给予的药水不会被修改。**

## 使用方法

1. 启动游戏并进入一局正式运行。
2. 按下 **G** 打开面板。
3. 在顶部直接选择 **卡牌 / 遗物 / 药水** 标签页。
4. 使用搜索框按名称或内部 ID 查找目标。
5. 点击一个物品进行标记。
6. 再次点击同一个已标记物品可取消标记。
7. 前往对应奖励或商店，让标记生效。

面板可通过按住顶部标题栏进行拖动。

## 安装

1. 安装 Slay the Spire 2 的 Mod 加载环境。
2. 将本项目编译得到的 `CardPickerMod.dll` 放入游戏 Mod 目录中的 `CardPickerMod` 文件夹。
3. 保留该 Mod 所需的清单和资源文件。
4. 重启游戏。

常见 Mod 目录示例：

```text
D:\steam2\steamapps\common\Slay the Spire 2\mods\CardPickerMod
```

## 从源码编译

在 PowerShell 中进入项目根目录后执行：

```powershell
cd "$HOME\Documents\StS2Mods"
dotnet build .\CardPickerMod.csproj
```

编译成功后，找到最新生成的 `CardPickerMod.dll`：

```powershell
Get-ChildItem "$HOME\Documents\StS2Mods" -Recurse -File -Filter "CardPickerMod.dll" |
Sort-Object LastWriteTime -Descending |
Select-Object -First 1 FullName, LastWriteTime
```

将输出路径中的 DLL 覆盖到游戏 Mod 文件夹中的同名文件，然后重启游戏。

## 联机说明

- 联机奖励替换功能仍建议先在私下房间中测试。
- 最稳定的方式是所有参与者安装相同版本的 Mod。
- 同一奖励页内，同时触发多个“替换型奖励”时，可能受到原版奖励跳过逻辑限制；建议先领取想保留的原版奖励，再领取标记目标。
- 商店中的卡牌、遗物、药水购买仍使用原版购买与扣费流程。

## 已知限制

- 游戏更新后，内部类名、字段或奖励流程变化可能导致 Mod 需要更新。
- 部分中文显示依赖系统字体和游戏字体回退。
- 标记在商店库存生成时就会消耗，即使最后没有购买该物品。

## 开发

主要源码位于：

```text
CardPickerModCode/
├─ CardPickerOverlay.cs
├─ CardPickerState.cs
├─ CardAndPotionShopPatch.cs
├─ RelicPickerPatch.cs
├─ CardRewardReplacementPatch.cs
└─ ClientOnlyCardRewardSyncPatch.cs
```

## 免责声明

本项目仅供学习、单人娱乐与获得参与者同意的私下联机使用。请自行备份存档，并在游戏更新后先进行测试。
