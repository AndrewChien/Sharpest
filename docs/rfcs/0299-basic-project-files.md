# RFC 0299：基础 .spproj 项目文件

状态：已实现基础项目读取。对应根设计第15.1／15.2节的简单项目驱动阶段。

## 项目身份与命令

Sharpest源码继续使用.sp，项目清单使用.spproj。check／interpret／emit-llvm／layout／build／build-library／run可用单个.spproj替代源码列表，扩展名不区分大小写；项目不能与其他项目或额外.sp输入混合。原有.sp多文件调用继续可用。项目只组织同次编译的源码和目标配置，不改变语言语义、所有权或原生运行时闭包。

~~~xml
<Project>
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <AssemblyName>Example</AssemblyName>
    <SharpestProfile>dev</SharpestProfile>
    <TargetTriple>x86_64-pc-windows-msvc</TargetTriple>
  </PropertyGroup>
</Project>
~~~

项目为无命名空间的Project XML，只允许PropertyGroup与ItemGroup直接子元素。不执行Sdk／Import／Target或MSBuild任务。未知元素、属性、条件、元数据和重复属性均报错，不能静默忽略。各属性和元数据值是去除首尾空白后的非空字面量，不计算$(...)、@(...)或%(...)表达式。XML注释可用，禁止DTD和外部实体。

| 属性 | 默认值 | 范围 |
| --- | --- | --- |
| OutputType | Exe | Exe或Library，区分大小写 |
| AssemblyName | 项目文件名去后缀 | 合法单文件名，不含路径分隔符，不以空格／点结尾 |
| SharpestProfile | dev | dev或release |
| TargetTriple | x86_64-pc-windows-msvc | 当前仅此目标 |
| EnableDefaultCompileItems | true | true／false，布尔文本不区分大小写 |

配置解析错误退出64并给出项目路径及可用的XML行列。文件／目录读取错误沿既有I/O失败退出2；源码语义错误退出1并保留真实.sp路径。实际导出契约错误退出64并附项目路径，当前没有对导出语义错误附加XML项行列。

## 源码发现、顺序与共享输入

默认递归发现项目目录下所有后缀为.sp的普通文件，扩展名不区分大小写；不发现.cs文件。每一层跳过bin、obj、artifacts、target、.git、.vs、.idea目录，名称不区分大小写；自动发现也跳过重解析点文件和目录，不沿目录联接／符号链接递归。按规范化绝对路径的Ordinal顺序组成输入，目录枚举顺序不影响结果。同一项目根前缀相同，排序反映项目内路径；partial字段／初始化顺序继续服从输入次序契约。

Compile只接收Include属性，值为单个字面.sp文件路径；支持相对项目目录的路径、..共享源码和绝对路径，支持空格及非ASCII字符。显式输入追加在默认发现之后，按XML中各ItemGroup及Compile出现顺序保留。使用Path.GetFullPath规范化后检查重复；文件系统路径比较在Windows不区分大小写，其他宿主区分大小写。重复报错而不重复编译或静默去重；显式项不存在报文件错误，项目最终没有源码则报配置错误。

~~~xml
<Project>
  <PropertyGroup>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="Program.sp" />
    <Compile Include="../shared/Parser.sp" />
  </ItemGroup>
</Project>
~~~

显式列举全部源码时关闭默认发现，否则已发现的同路径会被判为重复。当前不接受通配符、分号列表、Compile Remove／Update／Exclude、项目引用或包引用；需要精确选择时列举文件。不会隐式恢复依赖，也不把其他.spproj的源码自动导入。

## 目标与选项优先级

build按OutputType生成原生EXE或DLL；build-library仅接受Library项目。run／interpret只接受Exe；Library可check、emit-llvm或layout，不需要Main。Exe继续需要既有入口契约，不借项目类型绕过检查。Library的emit-llvm输出既有C导出包装IR。

最终profile按命令行--profile、项目SharpestProfile、dev依次选择，分别对应既有LLVM O2／O0路径。命令行-o／--out覆盖默认输出；默认位于项目目录bin/<profile>/<AssemblyName>.exe或.dll，不随调用工作目录改变。显式-o、--cache-dir和--timings路径继续相对调用目录解析，不重新解释为项目目录。原始.sp调用继续使用原有artifacts默认输出。

Library用NativeExport项配置公开C ABI名和实际源码函数：

~~~xml
<ItemGroup>
  <NativeExport Include="add" Method="Demo.Api.Add" />
</ItemGroup>
~~~

NativeExport只接受Include／Method属性，Exe不得声明。Library至少需要一个导出，可由项目或构建命令行--export提供。构建时命令行导出追加到项目导出之后，重名由既有导出契约拒绝；不静默覆盖项目项。--export只用于build-library或Library项目的build，check从项目读取导出。

check、layout、emit-llvm及构建共用现有实际导出校验：ASCII名称、去重、目标存在、访问性、唯一静态包装方法及既有C ABI参数／返回范围，不以非空字符串代替签名验证。Compilation.ValidateNativeExports只执行该校验，不发射IR、运行LLVM或链接，供驱动在检查阶段使用。原数值缓冲区、复制输出、别名／对齐和同步寿命契约保持。

## 诊断、成本与边界

--timings增加仅在项目输入时出现的project.load阶段，范围包括XML读取、校验、源码发现及路径整理；逐文件内容读取仍各在source.read中。阶段沿现有命令父范围关闭，项目加载失败也由既有报告路径记录退出结果。不改变报告schema，不把项目发现称为增量前端或零成本配置。

项目创建及省略输入时的当前目录项目发现由后续[RFC 0305](0305-project-creation-and-discovery.md)规定；显式项目和源码输入保持本RFC契约。此阶段没有SDK resolver、完整MSBuild求值、ProjectReference／PackageReference、NuGet恢复、格式化／迁移命令或正式包接口。显式写出这些配置会报错。根设计中的SDK示例仍是未来形式，不可当作当前已发布SDK使用；语言版本继续由固定编译器决定。当前原生平台保持Windows x64，不因项目中写出其他目标就交叉编译。

示例见[projects](../../examples/projects/README.md)，使用入口见[指南](../使用指南.md#项目文件)。定向短验证包括默认／显式源码顺序、共享路径、生成目录排除、非法配置、CLI各检查入口、真实导出契约、选项覆盖及两个小型原生项目；自动发现重解析点的分支目前没有另建联接／符号链接夹具。不安排长性能校准、旧原生矩阵或全仓回归，实际失败与结果写入[进度](../进度.md)。Rust仍为运行性能、内存及生成代码质量主对照；项目驱动功能不替代这些验收。
