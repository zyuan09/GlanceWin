## 构建和验证

在 Windows 10/11 x64、.NET Framework 4.8 环境运行 build.cmd，输出 bin\Glance.exe 和 bin\Glance.Taskbar.dll。将 Zig 0.13.0 加入 PATH 或设置 ZIG 为 zig.exe 完整路径，用于编译原生 C++ 扩展。无需 NuGet 包。另一种方式是使用安装了 .NET Framework 4.8 开发工具的 Visual Studio 打开 Glance.sln。

安装包包含 [libavif 1.4.2](https://github.com/AOMediaCodec/libavif/releases/tag/v1.4.2) 的 avifdec.exe。package.cmd 首次构建时下载官方 Windows 压缩包并校验 SHA-256，离线构建可提前将对应版本的 avifdec.exe 放入 bin。单独运行 build.cmd 时，如无该工具，AVIF 支持取决于系统解码器。

发布构建使用 [Inno Setup](https://jrsoftware.org/inno-setup/downloads) 7.1.1。将 ISCC 环境变量设为编译器完整路径，或将编译器加入 PATH。运行 package.cmd 完成编译、回归测试及打包。发布时只选 dist 目录里当前版本的 Setup-x64.exe。bin 中的文件仅用于本地开发测试。

运行 test.cmd 验证键盘状态、窗口排序、滚动、十三页设置布局、自动保存及隐藏窗口唤醒。请在交互式 Windows 会话中执行。界面测试会短暂打开设置窗，测试图像仅写入 bin。测试版将偏好重定向到随机 HKCU 测试项，测试完成后清理。设置 GLANCE_TRAY_TEST=1 可验证左键单击、同名冲突及改名。Windows 10 经典托盘设为 classic 时还会验证双击。可同时设置 GLANCE_WAIT_TRAY=1 等待 70 秒，观察图标离开临时区后的行为。

运行 perf.cmd 可在交互式 Windows 桌面上执行性能基准。测试创建 24 个屏幕外窗口，测量布局缓存、路径查询和分组操作，输出 DWM 注册、注销和更新次数。分组测试将动画时长设为零，用于比较准备阶段的开销。它不测量实际显示帧率。计数器只在定义 PERF_TEST 时编译。

单独编译测试入口 IconTest（定义 GLANCE_TEST）可在交互式桌面验证 DirectComposition 图标的颜色、透明度、位置和鼠标穿透。测试用固定颜色的窗口采样指定像素，请勿遮挡。输出的计时只包含应用线程的绘制与提交耗时，不代表完整帧时间。

## 结构

- Input 负责单键判断及键盘、鼠标监听。
- Services 负责配置迁移和登录启动。
- Core 负责空间记忆、窗口收集、排版和动画。
- UI、Rendering、Native 分别负责窗口交互、壁纸与绘制、系统接口。Overview 的局部类共享同一个 UI 生命周期。

偏好写在 HKCU\Software\Glance，首次启动从 HKCU\Software\WinView 复制缺失的八项设置。原有键保留。新旧单实例互斥锁并存，避免旧程序重复接管按键。
单独编译 tests\MigrationTest.cs 与 src 源码并指定入口 MigrationTest 可测试旧设置迁移。测试会创建随机的临时注册表键并清除。
可选 ListenerTest 会真实安装和卸载监听五次，测试期间请勿操作键盘。
运行 integration.cmd 可执行上述两项可选集成测试。
