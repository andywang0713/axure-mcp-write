#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
HOOK_DLL="$SCRIPT_DIR/AxureWriteMcp.dll"
AXURE_BIN="${AXURE_BIN:-/Applications/Axure RP 11.app/Contents/MacOS/Axure RP 11}"
PORT="${AXURE_WRITE_MCP_PORT:-41515}"

if [[ ! -f "$HOOK_DLL" ]]; then
  echo "[ERROR] Place AxureWriteMcp.dll next to this launcher."
  exit 1
fi

if [[ ! -x "$AXURE_BIN" ]]; then
  echo "[ERROR] Axure RP 11 executable not found."
  echo "Set AXURE_BIN=/path/to/Axure\\ RP\\ 11 if installed elsewhere."
  exit 1
fi

if curl -fsS "http://127.0.0.1:${PORT}/health" 2>/dev/null | grep -q '"read-write"'; then
  echo "[OK] Axure Read-Write MCP is already running at http://127.0.0.1:${PORT}/mcp"
  exit 0
fi

if pgrep -x "Axure RP 11" >/dev/null 2>&1; then
  echo "[INFO] Detected an existing unhooked Axure RP 11 process; launching a new MCP-enabled Axure RP 11 instance..."
fi

echo "Starting Axure RP 11 with Read-Write MCP Hook..."
nohup env DOTNET_STARTUP_HOOKS="$HOOK_DLL" AXURE_WRITE_MCP_PORT="$PORT" "$AXURE_BIN" >/dev/null 2>&1 &

for _ in {1..40}; do
  if curl -fsS "http://127.0.0.1:${PORT}/health" 2>/dev/null | grep -q '"read-write"'; then
    echo "[OK] Axure Read-Write MCP ready: http://127.0.0.1:${PORT}/mcp"
    exit 0
  fi
  sleep 0.5
done

echo "[WARN] Check ~/Library/Application Support/Axure/mcp-write-server.log if /health is not reachable."
