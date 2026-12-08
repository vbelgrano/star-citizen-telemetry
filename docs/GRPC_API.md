# API local gRPC de telemetría de Star Citizen

> **Estado:** verificado en el ejecutable de **4.10.3 LIVE** (build interno `4.10.201.48085`, P4 13220821,
> rama `sc-alpha-4.10.0`). El cliente está implementado y probado contra un servidor simulado con el mismo
> contrato. **Falta la prueba con el juego en marcha** (ver "Pendiente de verificar").
> CIG no documenta esta API: todo lo de aquí sale del propio ejecutable o, si se indica, de la comunidad.

## Qué es
El cliente del juego puede alojar un servidor gRPC local que emite telemetría continua de la nave y del
personaje. Es la **fuente principal** de la aplicación; `Game.log` es la complementaria
(ver [ARQUITECTURA.md](ARQUITECTURA.md)).

| | |
|---|---|
| Servicio | `sc.game.telemetry.v1.GameTelemetryService` |
| Método | `rpc TelemetryStream(TelemetryStreamRequest) returns (stream TelemetryStreamResponse)` (server-streaming; la petición va vacía) |
| Dirección por defecto | `127.0.0.1:2942` (texto literal en el ejecutable) |
| Transporte | HTTP/2 sin TLS (h2c) |
| Autenticación | ninguna conocida |
| Reflection | no; el esquema hay que extraerlo del `.exe` |

## Cómo activarla (4.10.x)
Configuración encontrada en el ejecutable (`SServiceConfigGrpcClientServer`):

| Variable de entorno | Clave interna | Descripción en el binario |
|---|---|---|
| `GRPC_CLIENT_SERVER_ENABLED` | `grpc.client.server.enabled` | "Boolean telling whether grpc services are hosted" |
| `GRPC_CLIENT_SERVER_ADDRESS` | `grpc.client.server.address` | dirección de escucha (por defecto `127.0.0.1:2942`) |
| `GRPC_CLIENT_SERVER_CHANNEL_ARGS` | `grpc.client.server.channel.args` | argumentos del canal gRPC (JSON) |

Pasos:
```powershell
setx GRPC_CLIENT_SERVER_ENABLED true
```
1. Cierra **del todo** el RSI Launcher (también el icono de la bandeja). El juego hereda las variables de entorno del launcher.
2. Abre el launcher y entra al juego.
3. Comprueba que escucha: `Get-NetTCPConnection -LocalPort 2942 -State Listen`

No cambies `GRPC_CLIENT_SERVER_ADDRESS` a `0.0.0.0`: expondría la API a la red sin autenticación.

**Problemas encontrados en la prueba del 28/11/2026:**
- El RSI Launcher llevaba abierto desde antes del `setx`. El juego hereda el entorno del launcher, así que arrancó
  sin la variable y el puerto 2942 no se abrió. Hay que cerrar el launcher del todo, no solo la ventana.
- El launcher estaba ejecutando en segundo plano el PTU con `-PSOCacheGen` (precompilación de shaders), que usa el
  mismo `StarCitizen.exe`. El juego LIVE arrancó entonces como **segunda instancia**: ventana `Star Citizen [2]`,
  log en `Game(1).log` y perfil `user\client\1`. Conviene que no haya ningún `StarCitizen.exe` antes de lanzar.

## Esquema
Ficheros reconstruidos a partir del descriptor protobuf embebido en el ejecutable (no hay campos inventados):
- [Protos/4.10.3/sc/game/telemetry/v1/api.proto](../Protos/4.10.3/sc/game/telemetry/v1/api.proto)
- [Protos/4.10.3/sc/game/telemetry/v1/types.proto](../Protos/4.10.3/sc/game/telemetry/v1/types.proto)

`TelemetryStreamResponse` lleva hasta seis bloques **opcionales**. No se sabe aún si cada mensaje los trae
todos o solo los que cambian; el cliente conserva el último valor de cada bloque (`LiveTelemetrySnapshot`).

| Bloque (`campo`) | Contenido |
|---|---|
| `vehicle` → `VehicleState` | `name`, `class_name`, `manufacturer`, `type` (nave/tierra/gravlev/barco), `lights_enabled`; opcionales: `doors`, `annunciators`, `flight`, `power` |
| `flight.instruments` | `speed`, `hydrogen_fuel`, `quantum_fuel`, `g_meter` (Gauge, opcional), `boost` (engaged, output, reserves, critical), `altitude`, `radar_altitude`, `vertical_speed_indicator`, `atmospheric_density`, `heading` |
| `flight.state` | `is_landed`; opcionales `gear`, `vtol`, `transformation` (retracted/deploying/deployed/retracting) |
| `flight.settings` | IFCS: `coupled`, `esp`, `gravity_compensation`, `g_safe`, `cruise_mode`, `speed_limiter`, `proximity_assist(_landing)`, `stability`, `core`, `wind_compensation`, `command_behaviour` (cada uno `Availability{enabled, active}`); HUD: `advanced_hud_*`, `course_prediction`, `flight_light_amplification`… |
| `power` | `powerplants`, `engines`, `weapons`, `coolers`, `life_support`, `gravity_generators`, `sensors`, `shield_generators`, `shield_emitters` |
| `annunciators` | `pwr`, `wpn`, `thr`, `shld`, `cool`, `qdrv`, `radr`, `prox`, `hit`, `misl` (nominal/off/minor·major flashing/on) |
| `doors` | `open_state` (opened/closed), `lock_state` (unlocked/locked) |
| `weapons` → `WeaponsFrame` | `preset_index`, `preset_name`, `weapons[]` (name, is_powered, ready_to_fire, contained_in_preset), `countermeasures[]` (decoy/noise, amount), `settings` (convergencia, pips, gimbals bloqueados…) |
| `actor` → `ActorFrame` | `vitals`: health, oxygen, hunger, thirst, body_temperature (Gauge), heart_rate, gravity, pressure, intoxication_level · `state`: locomotion (a pie/EVA/sentado), crew_role (piloto/artillero/tripulante), seat_name, **uec_balance** · `environment`: external_temperature, ambient_radiation_rate, breathable_atmosphere |
| `events` → `EventsFrame` | lista de `GameEvent.type`: actor_spawn, actor_dead, actor_enter_seat, actor_leave_seat, actor_respawn, actor_downed (**solo el tipo**) |
| `force_feedback` | resistencia/amortiguación por eje (angular, lineal), `gunfire`, `stick_shaker` |
| `turret` | `light_amplification` |

**Unidades:** CIG no las documenta. Las deducidas de las capturas en vivo están en "Verificado en vivo", más abajo.

## Lo que NO da esta API (→ Game.log)
Posición o coordenadas · nombre de la ubicación · destino y estado del viaje cuántico · misiones y contratos ·
compras/ventas (solo el saldo) · salud del casco y de los escudos · objetivos fijados y otros jugadores ·
detalle de muertes (quién, con qué) · zonas (armisticio, espacio monitorizado, jurisdicción) · shard/servidor ·
**acciones**: en 4.10.x es de solo lectura.

## Otros servicios del ejecutable (fuera de alcance)
Bajo `sc/game/` también hay `editor/mightybridge` (puente con el editor y Houdini), `editor/vqlengine` y
`examples`/`shard_sup`: herramientas internas de CIG, no se usan.

## Conexión desde Unity
- Unity no soporta HTTP/2 en su `HttpClient`, así que se usa **YetAnotherHttpHandler** (Cysharp, HTTP/2 nativo,
  paquete git `com.cysharp.yetanotherhttphandler#1.11.7`) con `Grpc.Net.Client` 2.67.0 y `Google.Protobuf` 3.28.3
  (DLLs netstandard2.1 en `Assets/Plugins/Grpc`). Todo dentro de Unity, sin procesos externos.
- Código generado en `Assets/Scripts/Grpc/Generated` (solo cliente), desde el esquema más reciente compatible
  (ahora `5.0.0-PTU`). Los tests .NET usan el mismo (`-p:ProtoVersion=...` para cambiarlo).
- `GrpcTelemetrySource` recibe el `HttpMessageHandler` inyectado: en Unity, `YetAnotherHttpHandler { Http2Only = true }`;
  en los tests .NET, `SocketsHttpHandler`.

## Desconexión y reconexión
Bucle de `GrpcTelemetrySource`:
1. **Sondeo TCP** del puerto cada 2 s (timeout de 500 ms). Si está cerrado, el estado es `WaitingForGame`:
   el juego está cerrado o la variable no está activa.
2. Puerto abierto → `Connecting` → se abre el stream → con la primera trama, `Streaming`.
3. Si el stream termina o falla (`RpcException`, socket), el estado es `Reconnecting`, se guarda `LastError`
   y se espera con backoff exponencial de 1 s a 10 s (se reinicia tras recibir datos).
4. Si el juego se cierra, el sondeo vuelve a fallar y el estado vuelve a `WaitingForGame`.

Cada cambio se publica en el bus como `LiveConnectionChangedEvent`. Todo esto está cubierto por tests contra
un servidor simulado (`Tools/Tests.DotNet`).

## 5.0 (PTU `5.0.202.46035`, extraído del ejecutable)
Esquema en [Protos/5.0.0-PTU](../Protos/5.0.0-PTU/sc/game/telemetry/v1/api.proto). **Compatible con 4.10.3:** mismo
paquete `sc.game.telemetry.v1`, todo son añadidos. Lo único que cambia de 4.10.3 es que `quantum_fuel` y `altitude`
pasan a `optional`, y eso es compatible a nivel de protocolo. El cliente actual funciona contra 5.0 ignorando lo nuevo.

**Métodos nuevos (canal de escritura):**
- `TriggerGameAction(action_name, optional hold_ms)` → estado `OK / UNKNOWN_ACTION / MAP_INACTIVE / RATE_LIMITED / FAILED / HOLD_NOT_ALLOWED / FILTERED` + mensaje.
- `ListTriggerableActions()` → lista de `{action_name, category, holdable}`.

**Datos nuevos en el stream** (gran parte de lo que hoy se saca de Game.log):
| Dónde | Campos |
|---|---|
| `header` (FrameHeader) | `sequence`, `game_time_unix_ms` |
| `vehicle` | `shields` (level, faces[]), `health` (casco), `master_mode` (NAV/SCM/stealth + spooled), `quantum_travel` (estado off/idle/aligning/traveling/cooldown, spool, calibración, **destino**, **ETA**, **distancia restante**) |
| `actor.state` | `operator_mode` (flight/combat/turret/missile/scanning/mining/quantum/refuel/salvage), `location` (**jerarquía de ubicación** con id + nombre, **jurisdicción**, **zona de armisticio**), `tracked_contract` (título, quién lo da, objetivo actual, objetivos hechos/total, fin), `crime_stat`, `player_name` |
| `game` (GameFrame) | estado (menú/cargando/en juego), `menu_open`, `game_mode`, `debug` (FPS, tiempos de frame, GPU, VRAM, ping, pérdida de paquetes, ancho de banda, rendimiento del servidor, **shard id/nombre**) |

**Activación en 5.0 (comprobado en el PTU 5.0.202 el 28/11/2026):** con solo `GRPC_CLIENT_SERVER_ENABLED=true`, el
log muestra `<GRPC Server> No services configured`: el servidor arranca, pero sin el servicio de telemetría. Cada
opción admite tres formas (argumento `--server-game-telemetry-enabled`, variable de entorno
`SERVER_GAME_TELEMETRY_ENABLED` y clave `server.game.telemetry.enabled`). Descripciones en el binario:
- `server.game.telemetry.enabled`: "Serve game telemetry on the local services server. Turning it on starts that server".
- `server.game.telemetry.trigger.actions.enabled`: "Allow external clients to trigger whitelisted game actions via the telemetry RPC".
- `server.game.telemetry.stream.interval.ms`: "Per-client stream write interval in milliseconds (50 = ~20Hz)".
- `grpc.client.server.external`: "Bind to 0.0.0.0 to accept connections from other computers".
- `grpc.client.server.port`: "Port the client-hosted gRPC server binds to, 1024 to 65535" (en 5.0 desaparece el texto `127.0.0.1:2942`).

Las variables de entorno `SERVER_GAME_TELEMETRY_*` **no surten efecto** en el PTU 5.0.202: no aparecen como
`[Env Var]` y el servidor sigue diciendo `No services configured`. En 4.10.3 el log dice `Services configured: 1`.
`user.cfg` en la carpeta del canal **sí se lee** (aparece como `[User CFG ] server.game.telemetry.enabled=true`) y
el componente se inicializa al entrar en partida (`Initializing Game Telemetry`), pero el servidor sigue sin el
servicio. Causa probable, según una cadena del binario: `GRPC Service Server already started, can not add to the
list of services`. Con `GRPC_CLIENT_SERVER_ENABLED=true` (necesaria en 4.10.3) el servidor arranca pronto y vacío,
y la telemetría de 5.0, que quiere arrancarlo ella, ya no puede registrarse.

Segunda prueba: `user.cfg` del PTU con `grpc.client.server.enabled=false` y las dos claves de telemetría. El
`user.cfg` **tiene prioridad sobre la variable de entorno**: el servidor vacío deja de arrancar. Pero, tras
`Initializing Game Telemetry` en partida, **no se abre ningún puerto** (comprobado durante más de 60 s).

**Conclusión (PTU 5.0.202.46035, 28/11/2026):** en esta build el servicio de telemetría no se registra con ninguna
de las dos configuraciones. Coincide con lo que dice la comunidad, que CIG lo tiene desactivado por ahora en 5.0. El
código para 5.0 (modelo, mapper, estado, dashboard, acciones) está listo y probado contra un servidor simulado, y se
verificará cuando CIG lo reactive. Se deja en `PTU\user.cfg`:
```
grpc.client.server.enabled=false
server.game.telemetry.enabled=1
server.game.telemetry.trigger.actions.enabled=1
```
Cuando lo reactiven, probar primero así. Si el log vuelve a decir `No services configured`, probar
`grpc.client.server.enabled=true`.

El juego registra en Game.log las variables de entorno que reconoce (`[Env Var  ] NOMBRE=valor`), lo que sirve
para comprobar que las ha heredado.

**Configuración** (cadenas del ejecutable 5.0): `server.game.telemetry.enabled`, `.stream.interval.ms`,
`.trigger.actions.enabled`, `.trigger.debounce.ms`, `.generate.without.clients`, `.test.data`,
`.debug.displayinfo`; variables de entorno `GRPC_CLIENT_SERVER_ENABLED`, `GRPC_CLIENT_SERVER_PORT`,
`GRPC_CLIENT_SERVER_EXTERNAL`, `GRPC_CLIENT_SERVER_CHANNEL_ARGS`. Según la comunidad, en 5.0 se activa con
`server.game.telemetry.enabled=1` en `user.cfg` (sin verificar en vivo). `.test.data` y `.generate.without.clients`
podrían permitir probar la API sin estar en una partida.

**Implementado (28/11/2026):**
- El código C# de `Assets/Scripts/Grpc/Generated` se genera ahora desde **`Protos/5.0.0-PTU`**. Al ser un
  superconjunto compatible, **verificado en vivo**: este cliente recibe sin problemas el stream de 4.10.3.
- Modelo normalizado y `ProtoV1Mapper` ampliados con todos los campos de 5.0: escudos, casco, modo maestro, viaje
  cuántico, ubicación, contrato seguido, CrimeStat, nombre del jugador, cabecera y `GameFrame`/depuración.
  `quantum_fuel` y `altitude` pasan a `float?` (null = no aplica).
- `GameState` usa los datos de 5.0 cuando llegan (ubicación, jurisdicción, armisticio, contrato, CrimeStat, shard,
  modo) en lugar de los deducidos de Game.log. El dashboard muestra casco, escudos, modo maestro, viaje cuántico con
  ETA y distancia, contrato seguido y CrimeStat; con 4.10.3 esos elementos se ocultan.
- **Acciones:** `IGameActionSink` (capa pura) + `GrpcGameActionClient` (`TelemetryHub.Actions`).
  **Verificado en vivo:** 4.10.3 responde `Unimplemented` a `ListTriggerableActions`, y el cliente lo traduce a
  `NotSupported` / `Supported = false`. Probado contra un servidor simulado tipo 5.0 (listar, ejecutar, `hold_ms`,
  estados) y tipo 4.10.3.
- Pendiente de probar contra el PTU real: unidades de `health` y `shields` (¿0–1 o 0–100?; el dashboard admite
  ambas), valores reales de `game_mode` y la lista real de acciones.

Procedimiento ante un parche:
```powershell
./Tools/Update-TelemetryProtos.ps1 -Version 5.0.0 -GameDir "C:\Program Files\Roberts Space Industries\StarCitizen\PTU"
```
El script extrae los `.proto` a `Protos/<versión>` (y lista todos los ficheros `sc/game/*` para detectar
servicios nuevos) y regenera el C#. Después:
- **Campos nuevos compatibles:** proto3 los ignora hasta que se mapean en `ProtoV1Mapper`.
- **Cambio incompatible** (paquete `v2`, servicio nuevo): se añade otro mapper o fuente; la UI no cambia,
  porque solo usa el modelo `SCTelemetry.Telemetry.Live`.

## Verificado en vivo (4.10.3, 28/11/2026)
- [x] Con `GRPC_CLIENT_SERVER_ENABLED=true` heredado del launcher, el juego escucha en `127.0.0.1:2942`
      (propietario: `StarCitizen.exe`). El cliente .NET (`Grpc.Net.Client`) recibe el stream sin errores.
- [x] **Frecuencia ~17 tramas/s** (intervalo medio ~57 ms, máximo ~130 ms). Medido en 3.252 tramas.
- [x] **Cada trama solo trae los bloques aplicables**: a pie, solo `actor`; `weapons` aparece al ocupar un asiento
      con control de armas; `events` solo cuando hay eventos.
- [x] Valores y unidades deducidos de `actor`: `body_temperature` en °C (36,5), `external_temperature` en °C,
      `gravity` en g (≈1,0), `oxygen` de 0 a 1, `hunger`/`thirst` de 0 a 100, `health` de 0 a 100,
      `heart_rate` en ppm (~60), `uec_balance` entero (aUEC). `pressure` varía entre 0,47 y 0,82; unidad sin confirmar.
- [x] `seat_name` es el nombre de entidad del asiento (p. ej. `GRIN_ROC_Seat_Driver_<id>`); `crew_role` pasa a `PILOT`
      unos segundos después de sentarse a los mandos.

- [x] **Bloque `vehicle` en nave espacial** (Drake Golem, a los mandos, 756 tramas): llega en todas las tramas junto a
      `weapons` y `actor`. Valores observados y unidades deducidas:
      | Campo | Observado | Unidad deducida |
      |---|---|---|
      | `speed` | 0 – 22,2 en vuelo estacionario | m/s |
      | `altitude` | 1.414 – 1.424 | m sobre el nivel del mar |
      | `radar_altitude` | 0,2 – 12,1 | m sobre el suelo |
      | `vertical_speed_indicator` | −12,2 – 11,4 | m/s |
      | `heading` | 26 – 172 | grados |
      | `hydrogen_fuel` | 0,98 | fracción 0–1 |
      | `quantum_fuel` | 0 (con el testigo QDRV en OFF) | fracción 0–1 (por confirmar con el motor cuántico activo) |
      | `g_meter` | actual ≈1,0, máximo 9,57 (un pico de 25 al encender) | g |
      | `atmospheric_density` | 0,55 | relativa (sin confirmar) |
      | `boost` | reservas 1, sin activar | fracción 0–1 |
      `name` = nombre de entidad (`DRAK_Golem_Teach_<id>`, el mismo que en Game.log), `class_name` = clase,
      **`manufacturer` llega vacío**. `annunciators`, `power`, `flight.state` (aterrizado, tren, VTOL) y todos los
      ajustes del IFCS cambian en tiempo real. `weapons` lista las armas montadas (2× `KLWE_LaserRepeater_S1`, con
      energía y listas) y las contramedidas (48 señuelos, 5 de ruido).
- [x] **Cliente dentro de Unity** (6000.3, Play mode, `YetAnotherHttpHandler` 1.11.7 + `Grpc.Net.Client`) contra el
      juego real: `WaitingForGame` → `Connecting` → `Streaming` sin errores ni reconexiones. Todo dentro de Unity,
      sin procesos externos.
- [x] Al encender la nave, las primeras tramas llegan con los valores a 0 o ausentes (`gear`/`vtol` sin valor,
      `engines=false`) hasta que los sistemas arrancan.

- [x] **Tren, aterrizaje y VTOL** en una Galaxy (29/11/2026): el tren envía la transición completa
      (`RETRACTED` → `DEPLOYING` → `DEPLOYED`), `is_landed` cambia al tocar el suelo y el VTOL se refleja en el
      dashboard (confirmado por el usuario).
- [x] **Las puertas no llegan** en 4.10.3: `doors` está siempre ausente, también al abrir la rampa o las puertas.
      El dashboard oculta el chip si no hay dato.
- [x] **Shard:** el nombre real (`pub_euw1b_13165946_330`) sale del log (`<Update Shard Id>` y `<Join PU> shard[...]`);
      en 5.0 también llegará por `GameFrame.debug.shard_name`.

## Datos que NO existen (comprobado el 29/11/2026)
- **Minería** (composición, calidad, masa o resistencia de la roca, estado del láser): no hay ningún campo en la API
  (ni en 4.10.3 ni en 5.0, donde solo existe `operator_mode = MINING/SCANNING`) ni líneas en Game.log (solo avisos de
  tutorial como "Mining - Scanning"). Revisados el esquema y 74 logs, incluido uno minando.
- **Contactos de radar** (naves cercanas, firmas, hostiles): tampoco hay nada en la API ni en el log. Los únicos
  indicadores relacionados son los testigos `prox` (proximidad), `misl` (misil fijado) y `hit` (impacto), que ya
  generan avisos y sonidos, y la salida de zonas de armisticio (aviso del HUD), que tiene sonido propio.
- **Carga de la nave** (SCU en la bodega, qué contenedores llevas): ni la API (ningún campo `cargo`, `scu` ni
  `inventory` en 4.10.3 ni en 5.0) ni el log lo informan. Del log solo sale lo que compras y vendes en terminal
  (cantidad en cSCU/cajas), así que el dashboard muestra un **balance estimado de la sesión** (comprado − vendido).
  No incluye lo minado, lo recogido a mano ni la carga de misiones; el progreso de entrega de una misión
  ("Entregar 0/8 SCU…") sí aparece como objetivo en Navegación.
- **Bloqueo de puertos de componentes** (poder desmontar piezas) y **bloqueo de puertas**: no se informan.
- **Alcance del radar** (km): no existe; solo `sensors` (encendido) y `radar_altitude` (altura sobre el suelo).
- **Dirección de vuelo** (útil en desacoplado): solo hay un `heading`, que es el **rumbo del morro** (comprobado en
  desacoplado: cambia al girar la nave aunque siga la misma trayectoria). No hay vector de velocidad, cabeceo ni alabeo. El modo **acoplado/desacoplado** sí llega (`flight_settings.coupled`) y se muestra
  junto a la brújula.
- **Casco puesto o quitado**: no hay campo; el log solo anota el equipo al cargar el personaje
  (`<AttachmentReceived> … Port[Armor_Helmet]` / `Port[helmethook_attach]`), no los cambios durante la partida.
- **Nombres de la party al crearla**: solo llega "Has creado grupo" y los marcadores con el id de cada compañero.
  El nombre se aprende si llega "X se ha unido a grupo" junto con un marcador nuevo, o lo pone el usuario
  (se guarda por id en `settings.json`).
- La única vía para estos datos sería leer la pantalla (captura + OCR del panel de escaneo o del radar). Es posible
  pero frágil (resolución, idioma, HUD) y queda fuera del alcance actual.

## Avisos del HUD que se interpretan (Game.log)
Además de misiones, zonas y economía, `GameState.Notifications.cs` saca datos de estos avisos (inglés y español):
lesiones (parte del cuerpo, gravedad, nivel de tratamiento; se borran cuando la cirugía de la cama médica trata esa parte, o al reaparecer), parálisis
parcial, órdenes de refinería completadas, grupo (entra, sale, líder, se disuelve), calibraciones de salto de otros
miembros, canal de nave (nave y dueño) y hangar (cola con puesto y espera, hangar listo). La party: al crearla el juego
solo avisa "Has creado grupo" (sin nombres) y los marcadores `<CPartyMarkerComponent RWES/UFES>` dan el id de cada
compañero que tienes cerca (no el nombre). Los nombres solo llegan con "X se ha unido a grupo" / "X ha dejado el grupo". Sin ver aún en español:
"grupo disuelto" y la cola del hangar.

## Observaciones y dudas (4.10.3)
- **Testigo WPN:** pasa a `MINOR_ON` (ámbar fijo) al encender las armas. Es estado, no fallo: se muestra como
  "Activas" y no genera aviso ni sonido (`AlertThresholds.IsStatusOnly`). Parpadeo o `MAJOR` sí avisan.
- **Vehículos de tierra: no envían `vehicle`.** Sentado al volante de un ROC solo llegan `weapons` (vacío) y
  `actor`. En una nave espacial sí llega.
- `manufacturer` llega vacío: hay que sacar el fabricante del prefijo de `class_name` (ya existe `VehicleRef`).
- **Eventos incompletos:** al sentarse dos veces no llegó `ACTOR_ENTER_SEAT`; sí llegó `ACTOR_LEAVE_SEAT`, unos 8 s
  antes de que la locomoción cambiara a "a pie". No conviene depender solo de los eventos: hay que deducir los
  cambios de estado también del snapshot (locomoción, asiento).
- El bloque `weapons` del ROC llega con `weapons[]` vacío y las contramedidas a 0; los `settings` sí cambian.

## Pendiente de verificar en vivo
- [ ] `quantum_fuel` con el motor cuántico activo; `speed` y boost a velocidad alta; `atmospheric_density` en el espacio.
- [ ] Qué se envía en el menú principal y durante la carga.

Fuentes de la comunidad:
[magmahindenburg/StarCitizenTelemetry](https://github.com/magmahindenburg/StarCitizenTelemetry) ·
[Purzifal/sc_make_proto](https://github.com/Purzifal/sc_make_proto) ·
[NoNaNelson/StarCitizenTelemetryServerExample](https://github.com/NoNaNelson/StarCitizenTelemetryServerExample) ·
[ShipBit/wingman-ai PR #521](https://github.com/ShipBit/wingman-ai/pull/521)
