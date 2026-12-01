# Modo PC + tablet

La misma app de Unity funciona en tres roles (`TelemetryHub` → **Modo de red**, o menú **SC Telemetry → Rol: …**):

| Rol | Dónde | Qué hace |
|---|---|---|
| **Local** | PC con el juego | Lee gRPC + Game.log y lo muestra (comportamiento original) |
| **Host** | PC con el juego | Igual que Local, y además **reenvía** los datos a las tablets de la red local |
| **Remote** | Tablet / otro equipo | Recibe los datos del Host y muestra el mismo dashboard. En móvil se elige solo |

## Por qué así (y no conectando la tablet al juego)
- El juego solo escucha en `127.0.0.1` y su API **no tiene autenticación**; en 5.0 incluye acciones. Abrirla a la red
  (`grpc.client.server.external`) permitiría a cualquiera de la red mandar comandos a tu nave.
- La tablet no puede leer `Game.log` (está en el disco del PC).
- El Host reenvía **en bruto** las líneas de Game.log y las tramas protobuf del juego. La tablet las pasa por el
  **mismo** parser, mapper y `GameState`: el estado es idéntico al del PC y los campos de 5.0 llegan sin tocar nada.

## Puesta en marcha
### En el PC
1. Menú **SC Telemetry → Rol: Host (este PC + tablets)** y guarda la escena (o cambia `Role` en el inspector del Hub).
2. Opcional, en el inspector del Hub:
   - El PIN y el interruptor de tablets están en la pestaña **Ajustes → Tablets** (se guardan en `settings.json`).
     La primera vez se genera un PIN aleatorio de 6 cifras; también se ve al pasar el ratón por el icono de la tablet (arriba a la izquierda).
   - `Allow Remote Actions`: permitir que la tablet ejecute acciones en el juego (5.0+). **Desactivado por defecto.**
   - `Relay Port`: 47621 por defecto (TCP). El descubrimiento usa 47622 (UDP).
3. Pulsa Play (o ejecuta la build). El icono de la tablet (arriba a la izquierda) queda en gris («Tablets · esperando
   (puerto 47621)» al pasar el ratón) y se pone verde cuando se conecta alguna.
4. **Firewall de Windows:** la primera vez Windows preguntará si permites a Unity (o a la app) comunicarse en redes.
   Marca **Redes privadas**. Si no aparece el aviso y la tablet no conecta, crea una regla de entrada TCP 47621 y UDP 47622.

### En la tablet
1. Instala la build (Android/iOS) o, para probar, abre el proyecto en otro equipo con el rol **Remote**.
2. Al arrancar aparece **Conectar con el PC**: el PC aparece solo en la lista (si están en la misma wifi). Tócalo,
   introduce el PIN si lo pide, y listo. También puedes escribir la IP del PC a mano.
3. La conexión se recuerda; si se corta, reconecta sola. Tocando la píldora `PC · …` se vuelve al panel.

### Probar sin tablet (en el mismo PC)
Dos instancias: la normal en **Host** y una build o segundo editor en **Remote** con IP `127.0.0.1`.
Con el Host en modo **Replay** (F1 → Replay) puedes probar todo sin el juego abierto.

### Ver cómo queda en la tablet (Device Simulator)
El proyecto incluye la Samsung Galaxy Tab A8 (SM-X200/X205: 10,5", 1920×1200) en
`Assets/Editor/DeviceSimulator/Samsung_Galaxy_Tab_A8.device`.
1. **Window → General → Device Simulator** (o, en la vista Game, cambia el desplegable *Game* por *Simulator*).
2. En la lista de dispositivos elige **Samsung Galaxy Tab A8** y gírala a horizontal con el botón de rotar
   (la app solo funciona en horizontal).
3. Dale a Play. En el simulador el rol no cambia solo a Remote (eso solo pasa en la tablet de verdad), así que
   puedes usar Replay o datos en directo como siempre.
4. Revisa las 7 pestañas, una por una:
   - que el texto se lea bien al tamaño real de la tablet (ajusta el zoom del simulador a 100 %, o pon la tablet
     al lado de la pantalla para comparar);
   - que nada se solape ni se corte, y que no salgan barras de desplazamiento;
   - que la barra de navegación de Android no tape nada: cuando la app no va a pantalla completa, el simulador
     le reserva 72 px abajo, igual que en la tablet.

**Escala:** en el PC la interfaz va a tamaño físico (96 ppp = 1:1). En la tablet y en el simulador se escala por
resolución, como si fuera una ventana de **1600×1000** (en la Tab A8, ×1,2), así que el simulador se ve igual que la
tablet real sin depender de los ppp que informe cada dispositivo. Si se ve grande o pequeño, usa **Ajustes → Tamaño
de la interfaz** (60-160 %); se guarda en cada dispositivo.

## Seguridad
- **PIN obligatorio por defecto** (6 cifras aleatorias, se puede regenerar). Sin PIN, cualquiera de tu red local
  puede **ver** tu telemetría.
- **El PIN no viaja por la red:** el PC envía un reto aleatorio de 16 bytes y la tablet responde
  HMAC-SHA256(PIN, reto). La comparación es de tiempo constante.
- **Límite de intentos:** 5 PIN incorrectos seguidos desde la misma dirección la bloquean 1 minuto.
- **Interruptor:** con *Permitir conexión de tablets* apagado no se abre el puerto ni se anuncia el PC.
- Las acciones remotas están **desactivadas** por defecto. Aunque las actives, el juego solo ejecuta las acciones de
  su lista blanca (`ListTriggerableActions`) y con 4.10.x no hay acciones.
- Los datos van sin cifrar por la red local (no salir a Internet: no abras el puerto en el router).
- El anuncio por UDP incluye el nombre del PC en Windows y si pide PIN.

## Protocolo (resumen)
TCP, mensajes `[tipo 1 byte][longitud 4 bytes LE][carga]`: `Hello` (versión 2, nombre) → `Challenge` (reto, ¿PIN?) → `Auth` (HMAC) → `Welcome`, `LogReset`, `LogLines`,
`LogIdle`, `LiveFrame` (TelemetryStreamResponse en bruto), `LiveState`, `ActionList*`, `ActionTrigger*`, `Ping`/`Pong`.
Al conectarse, la tablet recibe el histórico de la sesión (líneas del log) y la última trama; después, en directo.
Cada tablet tiene su cola: una tablet lenta no frena al PC (se descartan tramas en directo, nunca líneas del log).
Código: `Assets/Scripts/Network` (`RelayServer`, `RelayClient`, `RelayDiscovery`, `RelayProtocol`). Tests: `Tools/Tests.DotNet/RelayTests.cs`.

## Build para Android (pendiente de probar)
1. Unity Hub → instalar **Android Build Support** para 6000.3.24f1.
2. File → Build Profiles → Android → Switch Platform. Orientación horizontal recomendada.
3. El rol pasa a Remote automáticamente en móvil. El permiso de Internet lo añade Unity al detectar uso de red.
4. Descubrimiento en Android: la app pide un *multicast lock* (sin él, muchos Android descartan la baliza UDP). Para
   ello hace falta el permiso `android.permission.CHANGE_WIFI_MULTICAST_STATE`. Activa en Player Settings → Android →
   Publishing Settings → **Custom Main Manifest** y añade dentro de `<manifest>`:
   `<uses-permission android:name="android.permission.CHANGE_WIFI_MULTICAST_STATE" />`.
   Sin el permiso la app funciona igual, pero quizá el PC no aparezca solo: usa la IP manual (en el PC, `ipconfig`).
5. `Assets/link.xml` evita que IL2CPP elimine código de Protobuf/gRPC que se usa por reflexión.
6. iOS: hará falta `NSLocalNetworkUsageDescription` en el Info.plist (iOS 14+).
