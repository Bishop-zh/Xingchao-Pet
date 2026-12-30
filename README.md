# 星潮 · Xingchao Pet

一只住在 Windows 桌面上的小蓝鲸。滚动鼠标换肤，按住 Ctrl 再滚动就能缩放。默认显示本地时间，也可以同时显示多个中转站 / 多把 Key 的额度卡片，或干脆只留下桌宠。

**[下载 Windows x64 便携版](https://github.com/Bishop-zh/Xingchao-Pet/releases/latest/download/Xingchao-Pet-win-x64.zip)** · [发行记录与校验值](https://github.com/Bishop-zh/Xingchao-Pet/releases)

![八款皮肤：经典蓝白、开饭啦、3D 蓝瓷、绒绒午安、像素浪潮、月光绘本、3D 琉璃海、星夜鎏金](docs/skins.png)

## 开始使用

1. 在 Windows 10/11 x64 上下载上方 ZIP，右键选择「全部解压」。GitHub 自动生成的 Source code 是源码，不是可执行版本。
2. 双击 `Xingchao.exe`。首次启动会在桌面右下角显示桌宠和时钟，不需要安装 .NET、DeepSeek Harness 或登录账号。
3. 拖动桌宠到喜欢的位置。右键打开「外观设置」，可以单独调整桌宠和卡片的尺寸、相对位置与显隐。

| 操作 | 效果 |
| --- | --- |
| 鼠标停在桌宠上，滚动滚轮 | 循环切换 8 款皮肤 |
| Ctrl + 滚轮 | 缩放整个窗口，范围 60%–200% |
| 右键 → 显示信息卡片 | 隐藏或恢复时钟 / 余额 |
| 单击托盘图标 | 找回隐藏的桌宠 |
| 右键托盘图标 | 移回屏幕右下角、隐藏或退出 |

## 可选：余额查询

默认不发起余额请求，也不读取其他软件的配置。只想使用桌宠和时钟，可以跳过这一节。

右键 → **余额查询设置** → **＋ 新增**，为每条配置填写显示名称、自己信任的完整 HTTPS 查询地址和只读 API Key，点击「验证并保存」。不同站点用不同查询地址；同一站点的多把 Key 分别新增条目即可，最多 24 条。这不是聊天接口，也不是只填域名的 Base URL。请先确认接口支持以下约定：

- 使用 `GET` 和 `Authorization: Bearer <key>`。地址不能包含账号、查询参数或片段；客户端不跟随重定向。
- 返回 JSON，支持顶层对象或 `data` 对象，金额按美元显示。例如：

```json
{
  "balance": 25,
  "quota": { "limit": 10, "remaining": 7.5, "unit": "USD" }
}
```

### 多条目管理与显示

- 所有条目的额度同时显示，不轮播；超过 4 条时在卡片区域滚动查看更多。外观设置中的左右位置、卡片缩放和显隐适用于整组卡片。
- 每条卡片显示名称、额度类型、金额、成功更新时间与剩余比例（接口提供时）。每 3 分钟分别刷新；点击某张卡片仅刷新该条目，右键「立即刷新」刷新全部。一条超时或失败不会阻塞其他条目的显示。
- 查询失败时保留该条目的上次成功金额并标注警告；尚无成功读数时明确显示查询失败，不用 0 冒充余额。
- 在设置左侧选择条目后可编辑、删除，或使用「上移 / 下移」调整卡片顺序。保存前会验证正在编辑的条目；失败不覆盖已有配置。切换条目会放弃未保存的编辑。
- 编辑时密钥不回显，留空保留原密钥；可勾选移除钱包 Key。更换查询地址必须重新输入主 Key，以及仍要使用的钱包 Key，避免把旧密钥误发到其他站点。
- 原 1.0 单条配置会自动作为「默认账户」读取，下一次保存时升级为多条配置格式；升级后请勿用旧版本编辑该配置。删除最后一条后恢复离线时钟。隐藏卡片不会停止已绑定的查询。

若只返回 Key 限额，可选填**该条目同一接口**的第二把只读 Key 查询钱包。这仅用于补充同一账户的余额，不代表新增一张 Key 卡片。不同条目可能引用同一个钱包，因此**不将各条目金额相加**。

设置保存在 `%LOCALAPPDATA%\XingchaoPet`。地址与密钥通过 Windows DPAPI 按当前用户加密；这不防范已能以同一用户运行的其他程序。请勿分享该目录。要彻底卸载，退出桌宠，再删除解压目录和上述设置目录即可。

## 从源码构建

需要 Windows 与 .NET 10 SDK。项目使用 C#、WPF 和 WinForms 托盘图标。

```powershell
dotnet publish Whale.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:RuntimeFrameworkVersion=10.0.16 -o dist
foreach ($mode in '--test','--smoke') {
    $p = Start-Process .\dist\Xingchao.exe -ArgumentList $mode -PassThru -Wait
    if ($p.ExitCode -ne 0) { throw "$mode failed: $($p.ExitCode)" }
}
```

`--test` 检查接口格式、额度解析、多配置迁移、地址变更密钥保护、独立刷新状态、皮肤及多卡片布局；`--smoke` 用临时目录验证离线启动、托盘、DPAPI 加密存取与 v1 配置升级。`--desktop-test` 检查托盘和屏幕边缘定位。`--preview` 渲染单卡、多条目、设置与皮肤预览，使用虚构数据，不访问网络、不读取真实密钥、不抓取桌面。若本机另装了默认路径的 DeepSeek Harness，使用 `--dsh` 可同时启动它。

## 许可

[MIT](LICENSE)。经典蓝鲸图标沿用 [Lobe Icons 的 MIT 许可](LobeIcons-LICENSE.txt)。本项目为独立桌宠，非官方客户端。便携包附有 .NET 与第三方组件的许可声明。
