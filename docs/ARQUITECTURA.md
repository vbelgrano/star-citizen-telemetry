# Arquitectura

## Fuentes de datos
| Prioridad | Fuente | Qué aporta | Código |
|---|---|---|---|
| **Principal** | API local gRPC del juego (`127.0.0.1:2942`) | Telemetría continua: vuelo, combustible, potencia, testigos de aviso, armas, constantes vitales, saldo de aUEC, eventos básicos | `Scripts/Grpc` |
| Complementaria | `Game.log` | Lo que la API no da: ubicación, viaje cuántico (destino, combustible estimado), misiones, avisos del HUD, zonas, tiendas y comercio, naves destruidas, conexión y shard | `Scripts/Telemetry/Parsing`, `Sources` |

Detalle de la API: [GRPC_API.md](GRPC_API.md).

## Roles (modo PC + tablet)
`TelemetryHub.Role`: **Local** (solo este PC), **Host** (este PC + reenvío a tablets) y **Remote** (tablet).
En Remote, las fuentes locales se sustituyen por las del `RelayClient`, que implementan las mismas interfaces
(`ILogLineSource`, `ILiveTelemetrySource`, `IGameActionSink`): pipelines, estado y UI no cambian.
Detalles y puesta en marcha: [MODO_TABLET.md](MODO_TABLET.md).

## Capas
```
            ┌──────────────── Obtención ────────────────┐
 Juego ──►  │ GrpcTelemetrySource      LogTailer        │  (hilos de fondo)
 (gRPC)     │   └ ProtoV1Mapper          LogReplaySource│
 Game.log ► │     (proto → modelo)                      │
            └─────────┬────────────────────┬────────────┘
                      │ LiveTelemetryFrame │ líneas
            ┌─────────▼──────── Procesado / normalización ───────────┐
            │ LiveTelemetryPipeline        TelemetryPipeline          │
            │  · LiveTelemetrySnapshot      · TelemetryParser + reglas│
            │  · LiveGameEvent              · TelemetryEvent tipados  │
            └─────────┬───────────────────────┬──────────────────────┘
                      │  colas thread-safe     │
            ┌─────────▼──────── Comunicación con Unity ──────────────┐
            │ TelemetryHub (MonoBehaviour, hilo principal)            │
            │  · Live (snapshot)  · LiveUpdated  · Bus (EventBus)     │
            │  · State (GameState: combina gRPC + Game.log)           │
            └─────────┬──────────────────────────────────────────────┘
            ┌─────────▼──────── Representación ──────────────────────┐
            │ DashboardController (UI Toolkit) · overlay de depuración │
            └──────────────────────────────────────────────────────────┘
```

## Assemblies (asmdef)
| Assembly | Depende de | Motor Unity | Contenido |
|---|---|---|---|
| `SCTelemetry.Telemetry` | — | no | Modelo normalizado (`Live/`), eventos, parser de logs, `LogTailer`, `EventBus`, pipelines, estado (`State/`), traducción de la interfaz (`Localization/`) |
| `SCTelemetry.Simulation` | Telemetry | no | `LogReplaySource` |
| `SCTelemetry.Grpc.Generated` | Google.Protobuf, Grpc.Core.Api | no | Código generado desde `Protos/` (no editar) |
| `SCTelemetry.Grpc` | Telemetry, Generated, Grpc.Net.Client | no | `GrpcTelemetrySource`, `GrpcGameActionClient`, `Adapters/ProtoV1Mapper` |
| `SCTelemetry.Relay` | Telemetry | no | Modo PC + tablet: `RelayServer`, `RelayClient` (fuentes remotas), `RelayDiscovery` |
| `SCTelemetry.Core` | todo lo anterior + YetAnotherHttpHandler | sí | `TelemetryHub` (roles Local / Host / Remote) |
| `SCTelemetry.UI` | Telemetry, Core | sí | Interfaz. **No referencia gRPC.** |

Las capas sin motor se compilan y prueban también fuera de Unity (`dotnet test Tools/Tests.DotNet`).

## Estado de juego combinado (`Telemetry/State/GameState`)
| Dato | Fuente | Notas |
|---|---|---|
| Asiento, locomoción, rol | gRPC (snapshot) | Sentarse y levantarse se **deducen del estado**: en 4.10.3 no llega el evento de sentarse |
| Nave actual | gRPC `vehicle` → si no, la clase sacada del asiento → si no, deducida del log | Los vehículos de tierra no envían `vehicle`: se usa el asiento (`GRIN_ROC_Seat_Driver_…` → Greycat ROC) |
| Fabricante | Prefijo de la clase (`DRAK_` → Drake) | `manufacturer` llega vacío por gRPC |
| Saldo de aUEC y cambio en la sesión | gRPC | |
| Modo de juego, shard | Game.log | Menú = conexión `GameClient`; universo persistente = `{Join PU}` (luego solo reconecta `Replicant`) |
| Ubicación, zonas, jurisdicción | Game.log | Inventario local y avisos del HUD (inglés y español) |
| Viaje cuántico (destino, combustible estimado, saltos) | Game.log | Pasará a gRPC con 5.0 |
| Misiones, compras y ventas, naves destruidas | Game.log | Las operaciones rechazadas se descuentan |
| Muertes | gRPC `ACTOR_DEAD` (+ detalle del log) | Sin contar dos veces |

`GameState.Timeline` es el registro de actividad (máximo 300 entradas, en español, con categoría y marca de
histórico o importante). `Version` sube con cada cambio: la UI refresca solo cuando cambia.

## Reglas
- La UI solo usa `SCTelemetry.Telemetry` (modelo y eventos) y `TelemetryHub`. Nunca tipos de `Sc.Game.Telemetry.V1`.
- `ProtoV1Mapper` es el único sitio que conoce los tipos generados. Un esquema nuevo implica un mapper nuevo, no cambios en la UI.
- Los datos continuos se leen como snapshot (gana el último valor) y los discretos van por el bus.
- Nada bloquea el hilo principal: la lectura y el parseo ocurren en hilos de fondo, y Unity vacía las colas en `Update`.

## Uso desde scripts
```csharp
var hub = TelemetryHub.Instance;

// Telemetría continua (gRPC)
var speed = hub.Live.Vehicle?.Flight?.Instruments?.Speed;
hub.LiveUpdated += snap => { /* refrescar indicadores */ };

// Eventos (gRPC + Game.log)
hub.Bus.Subscribe<LiveConnectionChangedEvent>(e => Debug.Log(e.State));
hub.Bus.Subscribe<LiveGameEvent>(e => { if (e.Kind == LiveGameEventKind.ActorDead) { /* ... */ } });
hub.Bus.Subscribe<QuantumRouteReadyEvent>(e => Debug.Log(e.Destination));
```

## Tests
- `Assets/Tests/EditMode` (Unity Test Runner): parser, fuentes de log, mapper y snapshot.
- `Tools/Tests.DotNet`: lo anterior, más el cliente gRPC contra un **servidor simulado** (Kestrel h2c):
  espera al juego, recepción, reconexión, cierre del juego y parada.
  ```powershell
  dotnet test Tools/Tests.DotNet
  ```

## Plan
1. ~~Lector de Game.log~~ (hecho).
2. ~~Cliente gRPC + modelo normalizado~~ (hecho y verificado en vivo con 4.10.3, también dentro de Unity).
3. ~~Estado de juego combinado + dashboard en UI Toolkit~~ (hecho; falta revisarlo visualmente en Unity).
4. ~~Soporte del esquema 5.0~~ (hecho: modelo, mapper, estado y dashboard; compatible con 4.10.3, verificado en vivo).
   Falta probarlo contra el PTU real.
5. Escritura: ~~cliente de acciones~~ y ~~panel de acciones~~ (botón ACCIONES en la barra superior; solo aparece
   si el juego las admite, 5.0+). Desde la tablet pasan por el PC y solo si el Host lo permite.
6. ~~Modo PC + tablet~~ (hecho; probado con sockets locales y con un log real de 10 MB; falta probar en una tablet real).
7. ~~Historial de sesiones~~ (hecho): `Telemetry/History` resume cada log guardado (todos los canales) con el mismo
   parser y GameState; caché binaria en `persistentDataPath/history.bin`; botón HISTORIAL en el dashboard.
   Con tus logs: 76 sesiones, unas 172 h; el primer análisis tarda ~4,6 s y luego sale de la caché (~1 ms).
8. Hecho: el historial se ve en la tablet (la tablet lo pide al PC con `HistoryRequest`) y la build de Android real
   funciona (probada en una tablet el 1/12/2026).
