# SC Telemetry

Interfaz de telemetría para Star Citizen en Unity.
- **Fuente principal:** API local gRPC del juego → [docs/GRPC_API.md](docs/GRPC_API.md)
- **Fuente complementaria:** `Game.log` (este documento)
- Capas, assemblies y plan → [docs/ARQUITECTURA.md](docs/ARQUITECTURA.md)
- Ver la telemetría en una tablet (rol Host en el PC, Remote en la tablet) → [docs/MODO_TABLET.md](docs/MODO_TABLET.md)

## Uso rápido
1. Activa la API (una sola vez): `setx GRPC_CLIENT_SERVER_ENABLED true`, cierra del todo el RSI Launcher y vuelve a abrirlo.
2. Abre `MainScene` y usa el menú **SC Telemetry → Crear Telemetry Hub en la escena**. Crea el Hub, el overlay
   de depuración y el **Dashboard** (UIDocument + `DashboardController`). Guarda la escena.
3. Pulsa Play. El dashboard tiene una barra superior (iconos de estado de gRPC, Game.log y tablets —color = estado,
   detalle al pasar el ratón—, modo, shard, sesión, saldo en ¤ = aUEC),
   una fila de pestañas con el **aviso más grave** a la derecha (visible desde cualquier pestaña; pulsa para ir a él)
   y siete pestañas (se recuerda la última):
   - **Vuelo**: brújula, velocidad, altitudes, G, tren/VTOL/luces, testigos de cabina, combustible con autonomía
     estimada, boost, escudos y casco (5.0), control de vuelo.
   - **Nave**: ficha, potencia (en vuelo, los sistemas apagados se ponen en ámbar o rojo según su importancia; se
     configura en Ajustes → Sistemas apagados en vuelo), armas agrupadas y sus ajustes, contramedidas, testigos en detalle, vibración y
     resistencia del stick, HUD y ajustes (transformación, HUD avanzado, predicción de rumbo, freno + boost, boost sin
     G-safe, amplificación de luz en vuelo y torreta).
   - **Piloto**: constantes con iconos, cuerpo, entorno, situación, CrimeStat y lesiones.
   - **Navegación**: ubicación y zonas, viaje cuántico, misiones, grupo y tripulación (miembros, líder, canal de
     nave), refinería y hangar.
   - **Sesión**: gráficas de 5 minutos, duración, tiempo desde que apareciste y en el lugar actual, distancia,
     máximos, naves usadas, economía (balance por hora, mercancía comprada − vendida), combate y actividad.
   - **Historial**: todas tus sesiones guardadas.
   Los colores siguen umbrales configurables en el Hub (sección **Avisos**): verde, ámbar y rojo.
4. **Avisos sonoros** (`TelemetryAudioAlerts`, lo añade el Hub solo): tonos suaves generados por código que suenan
   al aparecer o empeorar un aviso y luego a intervalos (p. ej. altura sobre el suelo < 30 m: un tono cada 5 s;
   < 10 m: doble tono cada 2,5 s). También suenan la llegada de un salto cuántico, un contrato completado y la muerte.
   Botón **SONIDO / SILENCIO** en la barra superior (silencia sin tocar los ajustes).
5. **AJUSTES** (pestaña): todos los umbrales (altura sobre el suelo, combustible, autonomía, G, boost, casco,
   escudos, constantes, temperatura, pulso), sonido (activar, volumen, qué suena, probar cada sonido), altitudes en
   metros o pies, velocidad en m/s o km/h e **idioma** (español / English; la interfaz se reconstruye al momento). Se aplican al momento y se guardan en `settings.json` (ruta visible en la propia pestaña). Si no oyes nada en el editor, revisa que la pestaña Game no tenga
   activado *Mute Audio*.
6. **F1** muestra el overlay de depuración, con los botones **Live / Replay** (solo afectan a Game.log).
7. **Historial** (pestaña): resumen de todas tus sesiones guardadas en `logbackups` (LIVE y PTU): tiempo de juego,
   saltos, misiones, gastos/ingresos, naves y lugares más frecuentes.

### Idioma
Los textos se escriben en español en el código y `Telemetry/Localization/Loc.cs` los traduce al mostrarse
(diccionario en `LocTable.cs`: textos exactos y plantillas con huecos `{0}`). Un texto sin traducción se muestra en
español; para añadirlo basta una línea en `LocTable`. Los nombres de naves y lugares y los avisos del juego no se
traducen (llegan en el idioma del juego).

### Logo e icono de la app
Tres logos en `Assets/Art/Logos` (A retícula HUD, B indicador, C gráfica), generados con
`python Tools/Logos/make_logos.py Assets/Art/Logos 1024 a b c`. Menú **SC Telemetry → Logo** para elegir uno: pone el
icono de Windows y Android (adaptativo con fondo y figura), nombre «SC Telemetry», id `com.sctelemetry.dashboard`,
ventana redimensionable de 1600×900 en Windows y orientación horizontal en Android. Si el proyecto no tiene icono, se
aplica el A al abrirlo.

La carpeta del juego se elige en **Ajustes → Carpeta del juego** (vacío = detectar: Windows en varias unidades,
Wine/Lutris en Linux); el campo `gamePath` del Hub queda como valor por defecto del editor.

Configuración en el componente `TelemetryHub` (host y puerto de gRPC, ruta del juego, replay, etc.).

---
# Game.log (fuente complementaria)

## Suscribirse a eventos
```csharp
using SCTelemetry.Core;
using SCTelemetry.Telemetry;

var sub = TelemetryHub.Instance.Bus.Subscribe<QuantumRouteReadyEvent>(e =>
    Debug.Log($"Ruta a {e.Destination}, combustible {e.FuelEstimate}"));
// sub.Dispose() para darse de baja. Los handlers se ejecutan en el hilo principal.
```

## Eventos disponibles
| Evento | Origen en el log |
|---|---|
| `SessionStartedEvent`, `LogResetEvent` | arranque del juego / cambio de fichero |
| `ServerConnectedEvent`, `ServerDisconnectedEvent`, `JoinPuEvent` | canal de red, shard del PU |
| `PlayerSpawnedEvent`, `LocationReportedEvent` | spawn, ubicación al abrir inventario |
| `VehicleControlReleasedEvent`, `VehicleDestroyedEvent` | dejar los mandos, nave destruida |
| `QuantumTargetSelectedEvent`, `QuantumRouteCalculatedEvent`, `QuantumRouteReadyEvent`, `QuantumArrivedEvent` | viaje cuántico |
| `HudNotificationEvent` | avisos del HUD (texto en el idioma del juego, `MissionId` si es de misión) |
| `PartyMarkerEvent` | marcador de un compañero de party cerca (solo el id) |
| `MissionEndedEvent` | `<EndMission>`: fin de misión (Complete, Fail, Abandon, Deactivate). Única pista de un abandono |
| `ShopPurchaseRequestedEvent`, `CommodityTradeRequestedEvent`, `ShopTransactionResultEvent` | tiendas y comercio |
| `ActorDeathEvent` | muertes (formato conocido, aún no visto en tus logs) |
| `GenericLogEvent` | reglas propias de `StreamingAssets/telemetry_rules.json` |

`IsCatchUp == true` indica que el evento viene del contenido que ya había en el log al arrancar.

## Reglas propias sin recompilar
`Assets/StreamingAssets/telemetry_rules.json`: `category` (texto exacto entre `<...>`) o `contains`,
y `pattern` (regex .NET con grupos con nombre → `GenericLogEvent.Fields`).

## Estructura
- `Scripts/Telemetry` (sin dependencias de Unity): `LogLine`, eventos, reglas, `TelemetryParser`,
  `LogTailer`, `GameLogLocator`, `EventBus`, `TelemetryPipeline`.
- `Scripts/SImulation`: `LogReplaySource`.
- `Scripts/Core`: `TelemetryHub` (MonoBehaviour) + menú de editor.
- `Scripts/UI`: `TelemetryDebugOverlay` (provisional, se sustituirá en la fase 2).
- `Tests/EditMode`: tests NUnit (Window → General → Test Runner). `RealLogsTests` recorre tus logs reales.
