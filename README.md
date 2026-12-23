# KeyMacro · 按键精灵录制

> 开源地址：**[github.com/loveteemo/keyMacro](https://github.com/loveteemo/keyMacro)** · 作者 **teemo** · 免费无广告

Windows 10/11 x64 便携工具。录制键盘与鼠标，保存为 JSON 脚本，再按热键回放。无第三方依赖，分发只需一个 `KeyMacro.exe`。

下载与更新：**[loveteemo.com/software/KeyMacro](https://loveteemo.com/software/KeyMacro)**。在设置页打开「关于」，可点「更新到最新版」。

## 功能

- **录制**：键盘按下/抬起、鼠标点击/滚轮（可选鼠标移动）；兼容部分触控板的注入标记
- **坐标**：默认屏幕绝对（跨机器更稳），可选窗口相对
- **热键**：默认 `Ctrl+F6` 录制 · `Ctrl+F7` 停止 · `Ctrl+F8` 播放 · `Ctrl+F9` 紧急停止；可自定义，后台可用；写入 `KeyMacro.ini`
- **脚本库**：exe 同级 `scripts\` 目录，启动自动加载上次脚本
- **步骤编辑**：拖拽换序、双击步骤改间隔、双击「坐标」直接输入新坐标（右键可选「点屏幕改坐标」）、按类型/关键字筛选
- **取坐标**：主页实时显示鼠标坐标；点「取坐标」后在屏幕上点一下，坐标会复制到剪贴板
- **回放**：完整时间轴；状态栏与列表高亮当前步骤；循环 `0`=无限、可调速度

明确不做：图色找图、脚本语言、插件、联网驱动注入、反作弊规避。

## 使用

1. 运行 `KeyMacro.exe`（主页 / 设置两个 Tab）。
2. **主页**：播放 / 紧急停止、循环与速度；脚本库加载与保存；编辑步骤、取坐标。
3. **设置**：录制 / 停止按钮（平时用热键即可）、坐标模式、是否记录鼠标移动；自定义全局热键；「关于」里可更新到最新版。
4. 点 **编辑步骤** 展开列表；点 **收起步骤** 恢复小窗。
5. 脚本默认保存在 exe 同级 `scripts\脚本名.json`。

## 脚本格式

```json
{
  "version": 1,
  "name": "demo",
  "coordMode": "screen",
  "events": [
    { "delay": 0, "text": "第1行 键盘按下 Z", "type": "keyDown", "vk": 90, "scan": 44, "ext": false },
    { "delay": 80, "text": "第2行 键盘弹起 Z", "type": "keyUp", "vk": 90, "scan": 44, "ext": false }
  ]
}
```

`delay` 是距上一步的毫秒。要加长等待，只改这一条。`text` 带行号和动作说明，只方便查找，不参与回放。旧脚本里的 `t`（从起点累计的毫秒）仍能打开，保存后会写成 `delay` 和 `text`。回放按 `(间隔 / 速度)` 调度。

## 编译

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Package
```

使用系统自带 .NET Framework 4.x 编译器。编译后自动 `--self-test`。

## 限制

- 目标程序权限更高时，Windows 可能阻止 `SendInput`；工具不会自动提权。
- 普通消息定时器存在调度误差，高速回放不保证精确到毫秒。
- 录制热键本身不会写入脚本；合成输入（含本工具回放）会被忽略，避免反馈循环。

## License

MIT
