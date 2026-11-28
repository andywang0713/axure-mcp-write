# Axure MCP Write

为 Axure RP 11 提供本地读写 MCP。通过 .NET 启动钩子在 Axure 进程中加载插件，可查询原型结构、渲染截图，并直接编辑画布中的原生页面、元件和交互。构建时使用本地安装的 Axure RP 11 所附带的 MCP 程序集。

## 构建和启动

需要 Axure RP 11（原项目适配 11.0.0.4147+）和 .NET 10 SDK。首次启动前请在 Axure 中保存工作并退出已有实例。

**macOS**

```bash
dotnet build src/AxureWriteMcp/AxureWriteMcp.csproj -c Release -o dist
cp scripts/Start-Axure-MCP.command dist/
./dist/Start-Axure-MCP.command
```

默认从 `/Applications/Axure RP 11.app/Contents/MacOS` 查找 MCP 程序集。自定义安装位置时，构建命令加上 `-p:AxureAppDir="/path/to/Axure RP 11.app/Contents/MacOS"`，并在启动时通过 `AXURE_BIN` 指定 Axure 可执行文件。

**Windows（PowerShell）**

```powershell
dotnet build src/AxureWriteMcp/AxureWriteMcp.csproj -c Release -o dist '-p:AxureAppDir=C:\Program Files\Axure\Axure RP 11'
Copy-Item scripts/Start-Axure-MCP.bat dist/
.\dist\Start-Axure-MCP.bat
```

把示例中的 `AxureAppDir` 换成实际包含 `ModelContextProtocol.dll`、`ModelContextProtocol.Core.dll` 和 `ModelContextProtocol.AspNetCore.dll` 的目录，必要时通过 `AXURE_EXE` 指定可执行文件。也可以双击生成目录中的启动脚本。

## 连接 MCP 客户端

服务使用 Streamable HTTP，默认地址为 `http://127.0.0.1:41515/mcp`。如果客户端接受 `mcpServers` 配置：

```json
{
  "mcpServers": {
    "axure-rp": {
      "url": "http://127.0.0.1:41515/mcp"
    }
  }
}
```

可用 `http://127.0.0.1:41515/health` 检查状态。服务启动时可用 `AXURE_WRITE_MCP_PORT` 设置首选端口。该端口被占用时，请在 `mcp-write-server.json` 查看实际 URL。发现文件和 `mcp-write-server.log` 位于 macOS 的 `~/Library/Application Support/Axure` 或 Windows 的 `%LOCALAPPDATA%\Axure`。

服务监听本机回环地址，无登录验证。连接的 MCP 客户端可以读取、修改和保存当前打开的原型。

## 工具

- 文档和页面：`create_document`、`save_document`、`create_page`、`rename_page`、`delete_page`、`open_page`。
- 元件：`create_widget`、`batch_upsert_widgets`、`update_widget`、`delete_widgets`、`select_widgets`。
- 交互、批注和撤销：`add_interaction`、`clear_interactions`、`set_note`、`undo_redo`。
- 从本地 Axure 注册的读取工具包括 `list_documents`、`get_sitemap`、`get_page`、`get_interactions` 和 `get_screenshot`。用 MCP 的 `tools/list` 查看当前版本实际提供的工具。

使用同名配套 Skill `axure-mcp-draw`，可把参考图绘制成可编辑的 Axure 原型。

## 许可

项目源码使用 [MIT 许可证](LICENSE)。Axure RP 由用户自行安装，适用 Axure 的许可条款。
