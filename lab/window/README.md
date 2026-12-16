# Windows 隐藏浮窗验证

2026-12-17 在 Windows 10.0.26300.0、Windows PowerShell 5.1.26100.9818 上连续两次运行。可继续验证原生浮窗方案，尚不能据此认定实局可用。

## 复现

在允许本地脚本执行的 Windows PowerShell 5.1 或 PowerShell 7 中，从仓库根目录运行下列命令。

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File .\lab\window\Test-HiddenOverlay.ps1
```

以上命令只对本次本地脚本进程使用 RemoteSigned，不修改系统执行策略。无需安装依赖。

脚本仅创建一个隐藏的自有弹窗，不设置可见标志，不发送鼠标或键盘输入，不查询其他窗口。成功和断言失败均通过 `finally` 销毁窗口并注销窗口类。任一检查失败会抛错。

## 实测输出

```text
通过 ex=0x080800A8 alpha=180 flags=2 hit=-1 activate=3 hidden=true destroyed=true unregistered=true
```

扩展样式回读包含 `WS_EX_LAYERED`、`WS_EX_TOPMOST`、`WS_EX_NOACTIVATE`、`WS_EX_TRANSPARENT` 和 `WS_EX_TOOLWINDOW`。整体透明度参数回读为 180/255，标志为 `LWA_ALPHA`。向自己的窗口同步查询 `WM_NCHITTEST` 和 `WM_MOUSEACTIVATE`，窗口过程分别返回 `HTTRANSPARENT` 和 `MA_NOACTIVATE`。

这些结果仅覆盖隐藏窗属性和自定义消息响应。`HTTRANSPARENT` 的继续命中查找有同线程限制，本实验没有下层接收窗。真实跨进程点击穿透、显示时不抢焦点、前后台切换、视觉透明度、无边框及独占全屏下的覆盖效果与帧率影响均未验证。实局验证仍需先确认平台许可并另获授权。
