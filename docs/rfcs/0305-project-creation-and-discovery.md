# RFC 0305：项目创建与当前目录项目发现

状态：已实现基础console模板与当前目录唯一项目发现。对应根设计第15.1／15.2节，沿用[RFC 0299](0299-basic-project-files.md)的项目加载、源码收集与目标配置。

## 创建命令

~~~text
sharpest new console [-n|--name name] [-o|--output directory]
~~~

仅支持console模板，选项区分大小写、每项最多一次，值必须非空且不以连字符开头。未知模板／选项、缺值或重复选项返回64，不创建模板文件。new --help／new -h及new console --help／-h返回0，只显示帮助。

输出目录默认当前调用目录，显式相对路径也以调用目录为基准，允许创建缺失的多层目录。项目名默认取目标目录名；根目录等无法得出有效名称的位置须显式指定-n。名称必须是合法的单文件名，拒绝路径分隔符、控制字符、首尾空白、结尾点、MSBuild表达式及常见Windows保留设备名。名称可包含空格、Unicode和XML需转义字符，写入时正确转义，不作为源码标识符。

生成文件：

| 文件 | 内容 |
| --- | --- |
| Program.sp | 显式static int Main()，Console.WriteLine("Hello, Sharpest!")后返回0 |
| `<name>.spproj` | Project／PropertyGroup，显式OutputType=Exe和AssemblyName；其余使用现有默认值 |
| .gitignore | 仅缺少时创建，忽略bin/、obj/、artifacts/ |

源码以嵌入资源随CLI发布，后缀保持.sp；生成文件统一UTF-8无BOM、CRLF。模板不依赖仓库中的examples或原生产物。项目默认dev、默认收集源码、默认输出`bin/<profile>/<name>.exe`，均沿项目读取器契约。

## 文件保留与失败

写入前检查Program.sp和目标.spproj的同名文件／目录冲突，比较名称不区分大小写；任一冲突返回64，不先创建其他模板文件。已有.gitignore文件保持原字节，同名目录拒绝。已有无关文件保持，不提供--force覆盖选项。

保留文件不等于验证其内容：目标目录中已有其他.sp仍会参与项目默认源码发现，可能与模板发生类型或入口冲突。已有其他名称的.spproj也会保留，之后无输入命令将因多个候选而要求显式指定项目。

实际写入采用CreateNew，不覆盖预检后新出现的同名路径。写入失败时尝试删除本次成功打开创建的文件，不删除预先存在的文件或递归清空目录；新建的空目录可能保留。这不是事务型目录发布，对进程中断或回滚本身失败不作原子性保证。常规文件／权限失败沿既有SHP9001退出2。

创建成功打印绝对项目路径与显式run提示，返回0。该命令只生成文件，不执行构建、包恢复、MSBuild、Git初始化或IDE配置。

## 省略输入的项目发现

check、interpret、emit-llvm、layout、build、build-library、run解析原有驱动选项后，若没有位置输入，仅在当前调用目录顶层查找普通文件，按后缀不区分大小写识别.spproj。候选按绝对路径Ordinal排序：

| 候选数 | 行为 |
| --- | --- |
| 1 | 按现有显式项目路径流程加载 |
| 0 | 返回64，报告当前目录没有项目，提示显式提供源码或项目 |
| 大于1 | 返回64，按排序结果列出候选并要求显式指定 |

不向父目录上溯、不递归子目录，不将散装.sp当作隐式项目；同名后缀的目录不是候选。显式.sp列表或单个.spproj完全绕过自动项目发现，保留原有路径与混合输入校验。该步骤不同于项目加载后递归收集.sp源码的默认行为。

仅输入sharpest、没有命令时仍显示帮助并返回64。--help／-h保持显示全局帮助并返回0，不触发项目发现。

## 原有选项、输出与诊断

发现成功后复用原有项目加载及全部编译路径，--profile／-o覆盖、Library类型及真实C ABI导出校验、缓存和默认产物位置保持原契约。run／interpret仍先用--拆分驱动与目标参数，分隔符后形如--profile、-o或.spproj的参数不参与发现或选项解析。

--timings沿用报告schema，增加两个独立的command子阶段：

- project.create：模板参数与路径校验、目录及文件写入。
- project.discover：省略输入时的顶层项目枚举和唯一候选选择。

项目XML及源码列表仍由project.load记录，逐文件文本仍由source.read记录；显式输入没有project.discover，创建模板不进入frontend或原生后端。失败阶段也按既有报告规则保留，不把出现条目解释为成功。阶段诊断不包括进程启动，不是总体构建性能证明，完整边界见[构建诊断](../构建诊断.md)。

## 使用与验证范围

在仓库中构建CLI后，可以使用绝对DLL路径跨工作目录调用：

~~~powershell
$sharpest = (Resolve-Path src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll).Path
dotnet $sharpest new console -n Hello -o artifacts/hello
Push-Location artifacts/hello
dotnet $sharpest check
dotnet $sharpest run --profile release
Pop-Location
~~~

定向验证覆盖模板默认／显式名称、Unicode和XML转义、文件编码、保留与冲突、非法选项、帮助、发现范围和候选歧义、显式输入优先、目标参数隔离、阶段记录及Library校验；小型原生端到端用例覆盖创建后无输入release run和自定义输出dev build。纯参数和文件检查直接调用创建器，减少启动CLI子进程。

本阶段没有Library模板、全局模板安装、SDK resolver、完整MSBuild求值、包／项目引用、test／fmt／migrate或IDE集成。验证不依赖本机历史基准产物，不运行长性能校准、完整历史回放或全仓回归。实际批次、失败和范围只记入[进度](../进度.md)，本功能不构成Rust性能、内存或生成代码目标的验收。
