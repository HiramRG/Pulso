# Pulso

Widget para la barra de tareas de Windows 10 y 11 con el estado del equipo: procesador, gráfica, RAM, memoria de video, disco, red, batería y temperaturas.

## Instalar

1. Descarga `Pulso.exe` de la última versión publicada (Releases).
2. Ábrelo. Se instala en tu usuario, sin permisos de administrador.

Windows puede mostrar «Windows protegió su PC», porque el programa no tiene un certificado de pago. Se abre con **Más información > Ejecutar de todas formas**.

La primera vez, cuatro preguntas ajustan los límites a tu equipo.

- **Clic** en el widget: panel de detalle.
- **Clic derecho**: Ajustes, Administrador de tareas, actualizaciones y Salir.

## Privacidad

- El historial es opcional: un resumen por minuto en `%LOCALAPPDATA%\Pulso\historial`, que se borra a los 30 días. Puede incluir nombres de programas, nunca títulos de ventanas, archivos ni páginas.
- Ninguna lectura sale del equipo. No hay cuentas ni estadísticas de uso.
- La única conexión es a GitHub, para buscar y descargar versiones. GitHub ve tu IP, como en cualquier visita. La búsqueda automática se puede apagar.
- Todo el código que usa internet está en [`src/Updater.cs`](src/Updater.cs).

## Historial y recomendaciones

Pulso detecta los ratos de calor, con qué programa ocurren y si estaba el cargador puesto, y propone cambios. Son reglas fijas que se calculan en el equipo ([`src/Journal.cs`](src/Journal.cs)): no sustituyen el diagnóstico de un técnico.

## Temperatura del procesador

Windows solo permite leerla con un controlador. Es opcional: se instala [PawnIO](https://pawnio.eu/) y se activa el lector en Ajustes > Información. El lector es un proceso aparte con permisos elevados: solo emite temperatura y consumo, sin recibir órdenes ni usar la red.

## Publicar una versión

1. Cambia el número en `src/AssemblyInfo.cs` (las dos líneas) y el texto de `NOVEDADES.md`, y súbelos a `main`.
2. En la pestaña **Actions**, abre **Publicar versión** y pulsa **Run workflow**.

GitHub compila y publica `Pulso.exe`, y las copias instaladas lo detectan.

## Compilar

En Ubuntu: `sudo apt install mono-complete dotnet-sdk-8.0` y `./build.sh`. El resultado queda en `dist/Pulso.exe`.

## Créditos

Los sensores se leen con [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 0.9.6 (MPL-2.0, licencia en `lib/`), sin modificar.
