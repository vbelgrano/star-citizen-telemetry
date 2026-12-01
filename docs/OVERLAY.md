# Overlay para streamers (OBS)

Una página web local con fondo transparente que se actualiza sola con la telemetría de la nave. Se añade a OBS como
fuente de tipo **Navegador**; no hay que instalar nada más.

## Activarlo
1. En la app: **Ajustes → Overlay para streamers → Overlay para OBS (página local)**.
2. Copia el enlace (por defecto `http://127.0.0.1:47622/overlay`).
3. En OBS: *Fuentes → + → Navegador*, pega el enlace, ancho y alto a tu gusto y marca que el fondo sea transparente
   (si no, sale el fondo del navegador). Con la app cerrada o el juego sin conectar, el overlay se atenúa.

## Qué muestra
Nave, velocidad, altitud (o altura sobre el suelo si estás cerca), hidrógeno, combustible cuántico, boost, fuerza G,
escudos y casco (solo en 5.0), testigos de cabina y estado del viaje cuántico con su ETA. Las unidades (km/h o m/s,
metros o pies) salen de los Ajustes de la app. Los colores ámbar y rojo de las barras son orientativos
(hidrógeno 25 % y 10 %, escudos 50 % y 20 %…); no siguen los umbrales de Ajustes.

## Opciones del enlace
| Parámetro | Ejemplo | Efecto |
|---|---|---|
| `scale` | `?scale=1.5` | Tamaño (1 = normal) |
| `items` | `?items=ship,speed,fuel,lights` | Qué mostrar y en qué orden |

Elementos de `items`: `ship`, `speed`, `alt`, `fuel`, `qfuel`, `boost`, `g`, `shields`, `hull`, `lights`, `quantum`, `loc`.
Por defecto: `ship,speed,alt,fuel,g,shields,lights,quantum`. La **ubicación** (`loc`) no está en la lista por
defecto porque puede revelar dónde estás a quien te ve en directo.

## Privacidad y seguridad
- Desactivado por defecto. Desactivado no abre ningún puerto.
- Solo escucha en `127.0.0.1`: ni la red local ni internet pueden llegar a él.
- No incluye datos personales: ni tu nombre, ni tu saldo, ni tu grupo. La ubicación sí viaja en el JSON local
  (`/api/overlay`, solo desde tu PC), pero la página únicamente la dibuja si pides `loc`.
- Solo atiende `GET`; rechaza cabeceras `Host` ajenas (para que una web abierta en tu navegador no lo lea) y no envía
  cabeceras CORS.
- Si el puerto 47622 está ocupado, cambia `overlayPort` en `settings.json` (carpeta de datos de la app).

## Detalles técnicos
- `OverlayServer` (HTTP mínimo sobre `TcpListener`), `OverlayData` (JSON) y `OverlayPage` (HTML) en
  `Assets/Scripts/Network`. `TelemetryHub` genera el JSON en el hilo principal unas 5 veces por segundo y el servidor
  sirve la última copia; la página lo lee de `/api/overlay`.
- Tests: `Assets/Tests/EditMode/OverlayTests.cs` (`dotnet test Tools/Tests.DotNet`).
