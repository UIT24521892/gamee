## Requirements

#### Required Unity Packages
- `com.unity.nuget.newtonsoft-json`
- `TextMeshPro`
- `Unity UI`

#### Startup Project
- `Monopoly.Server`

## LAN Play

1. Run `Monopoly.Server` on the host machine. The server listens on `0.0.0.0:8080`.
2. On the host machine, open Windows Terminal as Administrator and allow the port:
   ```powershell
   netsh advfirewall firewall add rule name="Monopoly Server TCP 8080" dir=in action=allow protocol=TCP localport=8080 profile=private
   ```
3. On each Unity client:
   - Host machine: click `Connect Local`.
   - Other LAN machines: enter the host IP, for example `192.168.1.4`, keep port `8080`, then click `Join LAN`.
   The client saves the last successful endpoint with `PlayerPrefs`.
4. On the second machine, verify reachability if connection fails:
   ```powershell
   Test-NetConnection 192.168.1.4 -Port 8080
   ```
   `TcpTestSucceeded: True` means the client can reach the server.
