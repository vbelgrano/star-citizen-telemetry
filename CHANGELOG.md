# Cambios

## Sin publicar
- Fichas de naves, con imagen 2D u holograma 3D en Vuelo y Nave (los ficheros los pone cada usuario; no se incluyen).
- Ajuste para elegir 2D o 3D.
- Hologramas con superficies sombreadas: se reconoce mejor la forma de la nave.
- Desacoplado vuelve a verse en Vuelo.
- Balance por hora con la variación real del saldo (incluye misiones).
- Textos que faltaban en inglés.
- Datos de las fichas: rol, tamaño, tripulación y carga.
- Sin aviso de hidrógeno a 0 % con los motores apagados.
- VTOL atenuado con los motores apagados (el juego no actualiza el dato).

## 0.1.0 — primera versión pública
- Dashboard en siete pestañas: Vuelo, Nave, Piloto, Navegación, Sesión, Historial y Ajustes.
- Fuente principal: API local de telemetría del juego (gRPC). Complemento: `Game.log`.
- Avisos con umbrales configurables y sonidos suaves.
- Lesiones, misiones (también abandonadas), grupo y tripulación, refinería y hangar.
- Historial de todas las sesiones guardadas por el juego.
- Modo tablet: el PC reenvía los datos a una tablet Android de la red local.
- Español e inglés; metros o pies; m/s o km/h.
- Carpeta del juego configurable, con detección automática (otras unidades en Windows; Wine/Lutris en Linux).
- Versión de Linux experimental.
