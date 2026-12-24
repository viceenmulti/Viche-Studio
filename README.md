# Viche Studio

Grabador de pantalla para Windows, ligero y configurable, centrado en la grabación local y la codificación por hardware. La versión actual ofrece opciones de hasta **90 FPS**.

Viche Studio es un proyecto independiente con una interfaz simplificada inspirada en los flujos de trabajo de OBS Studio. No está afiliado a OBS Project.

## Objetivo

Ofrecer una aplicación de escritorio para Windows que permita capturar la pantalla y controlar la resolución, los FPS, el formato y el codificador desde una interfaz sencilla.

## Tecnologías

- C# y WPF sobre .NET 10.
- FFmpeg integrado como proceso independiente.
- Captura de pantalla mediante GDI/gdigrab (primera implementación).
- AMD AMF como primera ruta de codificación por hardware.
- NAudio para detectar dispositivos de audio y preparar su futura captura.

## Estado actual

- [x] Interfaz principal.
- [x] Detección y selección de monitores.
- [x] Vista previa del monitor seleccionado.
- [x] Descarga automática de FFmpeg LGPL durante la compilación.
- [x] Inclusión de FFmpeg en la carpeta de salida y publicación.
- [x] Grabación de pantalla funcional.
- [x] Selección de resolución: 720p, 1080p, 1440p y 4K.
- [x] Selección de FPS: 30, 60 y 90.
- [x] Selección de formato: MKV y MP4.
- [x] Opciones de codificación: AMD AMF, NVIDIA NVENC, Intel Quick Sync y x264.
- [x] Controles para pausar, reanudar y detener la grabación.
- [x] Detección de micrófonos y dispositivos de salida de audio.
- [ ] Captura y mezcla del audio del sistema y del micrófono.
- [ ] Captura moderna mediante Windows Graphics Capture / Desktop Duplication.
- [ ] Detección automática de encoders disponibles y selección segura según el hardware.
- [ ] Escenas y fuentes múltiples.

La grabación de vídeo ya fue compilada y probada correctamente. El límite actual de la interfaz es 90 FPS; el rendimiento efectivo depende del método de captura, la resolución, el encoder y el hardware.

## Compilar

Requisitos de desarrollo: Windows 10/11 y .NET 10 SDK.

Desde la raíz del repositorio:

```powershell
dotnet build .\VicheStudio.sln -c Release
```

En la primera compilación, el proyecto descarga FFmpeg LGPL para Windows x64 automáticamente. No hace falta instalar FFmpeg ni agregarlo al PATH.

Para generar una publicación autocontenida:

```powershell
dotnet publish .\src\VicheStudio\VicheStudio.csproj -c Release -r win-x64 --self-contained true
```

La carpeta de publicación incluye la aplicación .NET y FFmpeg en el subdirectorio `ffmpeg`.

## FFmpeg y licencias

La compilación utiliza un paquete LGPL de FFmpeg-Builds. FFmpeg es un proyecto de terceros y no forma parte del código fuente de Viche Studio. Se conservan los avisos y archivos de licencia disponibles en el paquete descargado. Antes de distribuir versiones públicas, se debe publicar también la información de versión, avisos y fuentes correspondientes al build exacto utilizado.

## Limitaciones actuales

La primera implementación de captura utiliza GDI/gdigrab. El audio todavía no se graba: por ahora, la aplicación solamente detecta los dispositivos disponibles. Las opciones de codificador aparecen en la interfaz, pero su disponibilidad depende del build de FFmpeg y de los controladores instalados.

## Licencia de Viche Studio

Licencia pendiente de definir.
