# Mejoras posibles de la app

Análisis del 1 de diciembre de 2026, sobre la versión 0.1.0 y el juego 4.10.x (LIVE).
Se han revisado la documentación de la API ([GRPC_API.md](GRPC_API.md)), el esquema `Protos/`, el código y **los 91 logs
de `logbackups` de un jugador** (recuento de categorías `<...>` y ejemplos reales). Todo son **propuestas**: nada de esto
está implementado salvo lo que se dice expresamente. Los ejemplos de log van sin nombres, ids ni shards.

> Esfuerzo: **S** (horas), **M** (un día o dos), **L** (varios días). Valor: **A** alto, **B** medio, **C** bajo.

## 1. Resumen: lo que más compensa

| # | Mejora | Fuente | Esfuerzo | Valor |
|---|---|---|---|---|
| 1 | ~~Aviso de choque fatal~~ **Descartado** (al chocar mueres: no es un aviso). ✅ **Muerte** detectada por `[ActorState] Dead` | Game.log | S | B |
| 2 | ✅ **Premios en aUEC** (`Awarded N aUEC`) y **balance corregido**: las ventas fallidas contaban como ingreso | Game.log | S | A |
| 3 | ~~Pre-filtro de ruido en el lector del log~~ **Descartado tras medir**: el parser ya indexa por categoría (búsqueda directa) y procesa 543 MB (2,7 millones de líneas) en 8,4 s en .NET, unos 65 MB/s | Game.log | M | A |
| 4 | **Verificar y activar 5.0** cuando CIG reactive la telemetría (escudos, casco, ETA, ubicación) | API 5.0 | M | A |
| 5 | ✅ **Cola de login** (posición y espera estimada) en la barra superior | Game.log | S | B |
| 6 | ✅ **Flota del jugador** ("19 naves en tu flota") en la línea del hangar. Las tiradas de nave del hangar siguen pendientes | Game.log | S | B |
| 7 | **Atraque**: por qué falla el autoatraque, tubo ocupado | Game.log | M | B |
| 8 | ✅ **Ruta cuántica bloqueada** ("obstrucción al rutear de X a Y") en el registro | Game.log | S | B |
| 9 | ✅ Cama médica: borra solo las lesiones de las partes operadas | Game.log | S | B |
| 10 | **Aviso en la tablet/móvil** cuando te impactan o te fijan un misil (notificación del sistema) | API | M | B |
| 11 | ~~Exportar la sesión (CSV/JSON)~~ **Aparcado** por ahora | App | M | B |
| 12 | ✅ Imágenes de naves en PNG de 512 px: se convirtieron los 60 GIF | App | S | A |
| 13 | ✅ **Overlay para streamers** (OBS, página local; ver [OVERLAY.md](OVERLAY.md)) | App | L | A |
| 14 | ✅ Paleta para daltonismo en Ajustes | App | M | B |
| 15 | ✅ Test de cobertura de traducciones y GitHub Actions con los tests .NET | Técnica | S | B |

✅ = hecho (código en `develop`, aún sin publicar en una release). Las demás siguen siendo propuestas.

## 2. Game.log: señales que hoy no se aprovechan

Las categorías con muchas líneas no son siempre útiles: la mayoría es ruido del motor (ver 2.3). Recuentos sobre los 91
logs de `logbackups` (no incluye el `Game.log` en curso). "Parseado" = ya existe un evento en `TelemetryParser`.

### 2.1 Candidatas con valor claro

| Categoría | Veces | Qué dice | Qué se puede hacer |
|---|---|---|---|
| `FatalCollision` | 6 | Choque mortal de un vehículo: pieza, zona, si el piloto eras tú, contra qué | **Descartado como aviso** (el choque fatal te mata: no hay nada que avisar). Solo serviría como causa en el registro de muertes |
| `[ActorState] Dead` | 9 | "Actor ... expulsado de la zona de una nave destruida" | Detectar **tu muerte** sin depender de `Actor Death`, que en estos logs no aparece nunca |
| `Boundary Violation` | 9 | Cuenta atrás de 3 s al intersectar con el "océano" de una zona | Aviso de que la nave va a ser eliminada por salir del mapa |
| `MED BED HEAL` | 10 | Cirugía en cama médica con las partes del cuerpo tratadas | Borrar solo las lesiones tratadas (hoy se borran todas) |
| `VehicleListQuery` | 1.314 | "Recuperadas N derechos de M vehículos" | Mostrar el tamaño de la flota; detectar un seguro caducado si N < M |
| `SetVehicleSpawningInformations`, `OnRequestFetchVehicles` | 236 / 3.824 | Petición de sacar una nave del hangar | Contador de naves sacadas y tiempo de espera en la sesión |
| `LandingArea_..._StowingVehicle` | 1.838 | Guardado automático de una nave en una plataforma | Registro de "nave guardada" y avisar si se guarda estando tú dentro |
| `SCItemVehicleLandingGearSystem::CheckAutoDockingRequirmentsMet` | 1.597 | Por qué falla el autoatraque, con las dos naves implicadas | Chip "Atraque" con el motivo del fallo |
| `CSCItemDockingTube::OnSetTubeState`, `ATC_ChangeTokenState_StateChanged` | 1.303 / 12 | Tubo abierto, cerrado, libre u ocupado | Estado del tubo de atraque de tu nave |
| `Found Obstruction while Routing` | 342 | "Obstrucción al rutear de A a B, ruta alternativa" | Aviso en Navegación: "la ruta a B pasa por una obstrucción" |
| `Player Requested Fuel to Quantum Target` | 482 | Petición de combustible cuántico para el destino | Estimación del combustible cuántico necesario antes de saltar (hoy solo hay `QuantumRouteReady`) |
| `AccountLoginQueueStatus` | 248 | Cola de login: posición y espera en segundos | Mostrar "cola 4.565 · ~1 h" mientras el juego arranca |
| `Change Server Start/End`, `Channel Disconnected` | 262 / 290 | Cambios de servidor y desconexiones | Contador de desconexiones por sesión y aviso de inestabilidad |
| `UpdateUsedGimbalMode` | 19 | "Configuración errónea de gimbal: vuelve a apuntado fijo" | Aviso en la pestaña Nave |
| `SetSalvageRepairAmmoCount_NoTarget` | 1.478 | Uso de la herramienta de recuperación sin objetivo | Detectar actividad de **salvamento** (hoy solo hay `operator_mode` en 5.0) |

### 2.2 Avisos del HUD sin interpretar

Se han contado los avisos `Added notification` de los 91 logs. Interpretados ya: armisticio, jurisdicción, hangar,
contratos, objetivos, calibración de salto de otros, lesiones, refinería. Sin interpretar:

| Aviso | Veces | Uso |
|---|---|---|
| `Awarded N aUEC` (premio de misión) | 25 | Sumar al balance como **ingreso de misión**, separado de comercio |
| `Contract Not Accepted: Contract Limit Exceeded` | 27 | Aviso "has llegado al límite de contratos" |
| `Journal Entry Added: ...` | 178 | Eventos del diario (por ejemplo del evento mensual); línea en el registro |
| `Entering/Leaving private property` | 23 | Aviso de zona privada (puede haber consecuencias de seguridad) |
| `Transaction Complete` / `Transaccion completada` | 43 | Confirmar compras aunque falte la línea de tienda |

### 2.3 Ruido que conviene filtrar pronto

Estas categorías suman **cientos de miles de líneas** y no aportan nada a la app. Filtrarlas antes del `LogTailer`
(coincidencia por prefijo de categoría) reduce CPU y la posibilidad de falsos eventos. **Medir antes** el coste real.

`No Manufacturer` (40.259) · `AttachmentReceived` (32.796) · `StatObjLoad 0x800 Format` (31.381) ·
`CObjectiveMarkerComponent::AddToPlayerDataBank` (30.670) · `Query Inventory` (30.492) · `ContextEstablisher*` (≈75.000) ·
`UpdateNotificationItem` (24.113) · `Request Personal Inventory Data` (19.679) · `ATC_Reset_VehiclesBeingStoredCleared`
(18.900) · `CSCLoadingPlatformManager::*` (≈60.000) · `Inventory *` (≈150.000 entre variantes) · `Local Route Guard - Server
Rerouted` (10.286) · `Failed to get starmap route data!` (4.506).

Y el nivel `[Error]`, que en el log actual es casi todo `Particle Emitter Rendered from multiple views!` (2.657) y
`Invalid path` (153): son del motor, no del jugador.

### 2.4 Lo que no se puede sacar del log (comprobado)

Posición y coordenadas del jugador (los `ZonePos` de los marcadores son de la misión, no tuyos) · minería ·
contactos de radar · carga de la nave · alcance del radar. Ver [GRPC_API.md](GRPC_API.md), sección "Datos que NO existen".
La única vía sería leer la pantalla (captura + OCR), frágil por resolución, idioma y HUD.

### 2.5 Cómo contar ingresos (hallazgo del 1/12/2026)
La app decía haber ingresado más de 100 millones por comercio. Causa: una venta de mercancía solo deja en el log la
**petición** (`SendCommoditySellRequest`, con el `amount`), y cuando el servidor la rechaza lo anota únicamente en otra
categoría de nivel `[Error]` (`RmToken_CommodityTransactionResponse`, `result[InvalidQuantityError] type[Selling]`).
En los logs reales, **48 de 56 peticiones de venta fallaron** (el mismo importe reintentado una y otra vez) y cada
una se sumaba como ingreso. Una venta **correcta no deja ninguna confirmación en el log**.

Reglas que se siguen desde entonces:
- Una venta cuenta al pedirla y se revierte si llega el error de esa transacción (dentro de 30 s).
- La verdad es el **saldo de la API gRPC**: `BALANCE POR HORA` y la variación de sesión salen de ahí, no de las peticiones.
- Los **premios de misión** (`Awarded N aUEC`) se cuentan aparte de los ingresos del comercio.
- Los textos de log solo se han visto en inglés para los premios; la variante en español está sin verificar.

## 3. API de telemetría

### 3.1 Con 4.10.x (disponible hoy)
- Está todo mapeado en `ProtoV1Mapper`; lo que falta no es dato sino **presentación**:
  - **Fuerza G por tramos de tiempo** y alarma de "blackout" (G sostenida) con el pico ya guardado.
  - Consumo de **hidrógeno** por minuto como gráfica en Sesión (hoy solo autonomía estimada).
  - Ajustes del IFCS: mostrar el cambio de modo en el registro ("pasas a desacoplado") para revisarlo luego.
- **Dudas abiertas** (ver "Pendiente de verificar en vivo" en [GRPC_API.md](GRPC_API.md)): `quantum_fuel` con el motor
  cuántico activo, velocidad y boost a alta velocidad, densidad atmosférica en el espacio, qué envía el menú y la carga.

### 3.2 Con 5.0 (a la espera de que CIG reactive la telemetría)
El código ya está hecho y probado contra un servidor simulado. Cuando funcione:
1. Verificar **unidades de `health` y `shields`** (0–1 o 0–100) y los valores reales de `game_mode`.
2. Probar la lista real de **acciones** (`TriggerGameAction`): botones en la tablet (tren, luces, modo de vuelo) con
   confirmación y límite de frecuencia; solo si el usuario activa `trigger.actions.enabled`.
3. **FPS, ping, pérdida de paquetes y shard** en un widget de rendimiento (`GameFrame.debug`).
4. Retirar de `GameState` la deducción desde el log (ubicación, jurisdicción, contrato) cuando haya datos de la API.
5. Reintentar `user.cfg` con `server.game.telemetry.enabled=1` y `grpc.client.server.enabled=false` (receta en la doc).

## 4. Producto y experiencia de uso

| Idea | Detalle | Esf. | Valor |
|---|---|---|---|
| **Perfiles por nave** | Umbrales de aviso distintos por nave (autonomía, G) y recordados | M | B |
| **Exportar sesión** | CSV/JSON de la sesión y del historial; opción de copiar el resumen | M | B |
| **Overlay para streamers** | Página local transparente (fuente de navegador de OBS) con velocidad, combustible y avisos | L | B |
| **Notificación en la tablet** | Aviso del sistema Android con impacto, misil fijado o combustible bajo (sonido ya existe) | M | B |
| **Ruta de comercio** | Beneficio por mercancía y por ubicación (los shop ids ya llegan), aUEC por hora por ruta | L | B |
| **Tablet con historial** | Reenviar el historial desde el PC (pendiente en [ARQUITECTURA.md](ARQUITECTURA.md)) | M | B |
| **Accesibilidad** | Paleta apta para daltonismo en testigos, tamaño de letra independiente del zoom, navegación por teclado | M | B |
| **Más idiomas** | La tabla `LocTable` ya admite añadir; falta un test que avise de cadenas sin traducir | S | C |
| **Aviso de versión nueva** | Leer la última release de GitHub, **solo con opt-in** (es la única salida a internet; hoy no hay ninguna) | S | C |
| **Presencia en Discord** | Mostrar "volando en X / en misión"; opt-in y sin datos personales | M | C |

## 5. Mejoras técnicas

- **Imágenes de naves:** 60 de 62 son `.gif`, que `ShipCatalog` no carga (solo PNG o JPG). Convertirlas a PNG de 512 px
  (el tamaño que ya usa la ficha) con un script en `Tools/Ships`. Es la mejora más barata con efecto visible.
- **Tamaño de la APK (232 MB):** casi todo son hologramas. Opciones: comprimirlos (el formato `.holo` es binario sin
  compresión), o sacarlos a un **paquete de naves** descargable aparte.
- **Integración continua:** ✅ `.github/workflows/tests.yml` ejecuta los tests .NET en Ubuntu y Windows. Sin
  verificar aún en GitHub (depende de que `setup-dotnet` ofrezca .NET 11).
- **Test de traducciones:** ✅ `TranslationCoverageTests` falla si un texto con tilde de la UI no tiene entrada en
  `LocTable`. No cubre los textos con valores dentro (se hacen con plantillas).
- **Instalador y firma:** SmartScreen avisa porque el exe no está firmado. Un instalador (Inno Setup o MSIX) y un
  certificado de firma de código lo evitan.
- **Linux:** sigue marcado como experimental; falta probarlo en Wine/Lutris y documentar el `user.cfg` equivalente.
- **Depuración:** `TelemetryDebugOverlay` es provisional (se sustituyó por el dashboard); valorar quitarlo de las builds.
- **Registro de actividad de la app:** un `app.log` rotativo con errores de conexión ayudaría a diagnosticar problemas
  de usuarios sin pedir capturas.
- **Versión de las builds:** `bundleVersion` ya está en 0.2.0 (y `AndroidBundleVersionCode` en 2); hay que subirlo
  con cada release para no empaquetar una build antigua por error.

## 6. Hoja de ruta

Decisiones del autor (1/12/2026): el overlay para streamers interesa mucho; el balance debe revisarse y llevar los
premios; el aviso de choque fatal no tiene sentido; exportar la sesión se deja para más adelante. Cada mejora va en su
propia rama `feature/*` desde `develop`.

| Versión | Contenido | Estado |
|---|---|---|
| **0.2** | PNG, balance corregido + premios, overlay para OBS, señales del log (muerte, ruta bloqueada, cola de login, cama médica, flota), paleta para daltonismo, test de traducciones, GitHub Actions | **Hecho en `develop`**; falta comprobarlo en Unity, compilar las builds y publicar la release (versión ya en 0.2.0) |
| **0.3** | Atraque (autoatraque fallido, tubo ocupado), tiradas de nave del hangar, perfiles de umbrales por nave | Por hacer |
| **0.4** | Notificaciones en la tablet, accesibilidad ampliada (tamaño de letra, teclado), instalador y firma | Por hacer; las notificaciones necesitan el paquete *Mobile Notifications* de Unity |
| **0.5 / 1.0** | Verificación de 5.0 y acciones desde la tablet, paquete de naves aparte | Depende de CIG (5.0) |

**Decididas y no hechas:** *perfiles por nave* exige rediseñar Ajustes (hoy los umbrales son globales y los sliders
editan un único conjunto); *notificaciones en la tablet* no se pueden hacer sin añadir un paquete a Unity y probarlo en el
dispositivo. Por eso van a versiones posteriores.

**Pendiente de comprobar en la app (no se ha podido compilar en Unity; los tests .NET sí pasan):**
- Balance: que `INGRESADO (comercio)` ya no suma ventas rechazadas y que `PREMIOS DE MISIÓN` crece con los avisos.
- Historial: que ya no sale la cifra inflada y que las sesiones aparecen mientras analiza.
- Overlay: que el puerto 47622 se abre al activarlo en Ajustes y que OBS lo muestra con fondo transparente.
- Imágenes: que las fichas con PNG se ven (necesitan abrir Unity una vez para regenerar los `.meta` completos).
- Paleta para daltonismo: que el interruptor de Ajustes cambia los colores de estado y se ve bien en la tablet.
- Cola de login, flota y avisos de ruta bloqueada: se ven con el juego abierto (los tests usan líneas reales del log).

## 7. Límites y precauciones

- La API de telemetría es **de solo lectura en 4.10** y CIG puede cambiarla o quitarla en cualquier parche.
  `Tools/Update-TelemetryProtos.ps1` regenera esquema y código tras cada parche.
- Las acciones de 5.0 modifican el juego: exigir confirmación, respetar `RATE_LIMITED` y mantenerlas desactivadas por
  defecto.
- Cualquier función que **envíe datos fuera del equipo** (versión, Discord, overlay) debe ser opcional y estar
  documentada en el README ("¿Es seguro?").
- Los textos de log varían con el idioma del juego (ya se cubren inglés y español); cualquier regla nueva debe probarse
  en ambos con los logs reales (`RealLogsTests`).

## 7. Reputación y experiencia por misión: no disponible
Revisados los 91 logs: no hay ningún aviso ni línea con los puntos de reputación o experiencia ganados. Solo aparece el
canal gRPC del juego con el servicio de reputación de CIG (`ReputationService`), sin contenido, y el texto de plantilla
`~mission(ReputationRank)` sin resolver en avisos de contratos compartidos. La API local (`Protos/`) tampoco expone
reputación. Se podrá añadir si CIG la publica en la telemetría; mientras tanto no se puede mostrar.

## 8. Hechas durante la 0.2 (ideas de diferenciación)
- ✅ Cuaderno de a bordo, rentabilidad por hora y estadísticas por nave en Historial.
- ✅ "Mientras no mirabas": aviso al volver a la app (`AwayDigest`, `DashboardController.Away.cs`).
- Pendiente para la 0.3: alerta predictiva de combustible (llegar al destino con margen) y overlay ampliado.
