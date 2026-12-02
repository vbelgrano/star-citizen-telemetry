# Estado del proyecto (1 de diciembre de 2026)

Nota interna de trabajo. Ideas y mejoras pendientes: [MEJORAS.md](MEJORAS.md).

## Publicado
- **0.1.0** en GitHub (Release con Windows, Android y Linux, con las naves incluidas), más las capturas del README.
  Historial reiniciado: un único commit inicial, rama `release/0.1.0` y tag `v0.1.0`.

## Incluido en la release (antes en la rama `feature/ship-data`)
- Fichas de naves (`Assets/Resources/Ships`, 268; 265 con holograma) e imagen o nave en 3D en **Vuelo** y **Nave**.
- Ajuste 2D / 3D, arrastrar imagen o `.holo` a la ficha, opción de incluir las naves en builds personales
  (ver [NAVES.md](NAVES.md)).
- Correcciones: desacoplado visible; hidrógeno a 0 con motores apagados ya no avisa; VTOL atenuado con motores
  apagados.

- Balance por hora calculado con la variación real del saldo, desde que la app ve el primero.

## Copias de seguridad
- Copia local en `Documentos\SC Telemetry backup` (historial git en `repo.bundle` y los ficheros de naves).
  Se recupera con `git clone repo.bundle carpeta`.

## En `develop`, sin publicar (0.2.0)
Balance corregido y premios de misión, overlay para OBS, imágenes en PNG, historial que se rellena al analizar, cinco
señales nuevas del log, paleta para daltonismo, test de traducciones, GitHub Actions, autonomía por nave, rentabilidad por hora y cuaderno de
a bordo en Historial. Detalle en
[CHANGELOG.md](../CHANGELOG.md). La versión del proyecto ya es 0.2.0.

## Pendiente
- Abrir Unity, comprobar lo de la 0.2 (incluidos el cuaderno de a bordo y la rentabilidad del Historial) (lista en [MEJORAS.md](MEJORAS.md), "Pendiente de comprobar") y subir los
  `.meta` que regenere Unity.
- Compilar las tres builds con el menú de naves activado y publicar la release 0.2.0 (el tamaño del APK es de 232 MB).
- Comprobar que el workflow de GitHub Actions funciona en GitHub.
- Perfiles de umbrales por nave y notificaciones en la tablet: exigen más trabajo (ver MEJORAS.md).
- Tres naves sin holo (Anvil F7A, Anvil F8C, Kruger P-52): muestran "Sin imagen ni holograma para esta nave".

## Permisos necesarios para publicar las naves
El autor declara tener permiso para publicar las imágenes y los hologramas de `Assets/Art/Ships/`. Las naves siguen
siendo propiedad de CIG. Las builds públicas no incluyen las naves salvo que se marque el menú de uso personal.

- Decisión del autor: publicar en el repositorio las imágenes y hologramas de `Assets/Art/Ships/`, bajo su
  responsabilidad.
- Esto no es asesoramiento legal.

## Observado en la API (4.10)
- Desacoplado llega como `ifcs_coupled.enabled = false`.
- Con los motores apagados `hydrogen_fuel` llega a 0 aunque la planta esté encendida.
- Con los motores apagados el estado del VTOL no se actualiza.
- En salto cuántico el testigo THR queda en rojo (en cabina se ve GAS): es del juego. La velocidad llega a 0.
- Los vehículos terrestres no envían `vehicle`; la app solo sabe cuál es por `Game.log`.
- No hay alcance de radar ni contactos.
