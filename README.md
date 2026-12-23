# Viche Studio

Grabador de pantalla para Windows, ligero, potente y configurable, con codificación por hardware y objetivo de hasta 120 FPS.

Viche Studio es un proyecto independiente inspirado en los flujos de trabajo de OBS Studio, con una interfaz simplificada y centrada en la grabación local. No está afiliado a OBS Project.

## Objetivo

Aplicación de escritorio para Windows que permita grabar pantalla, ventanas y juegos, con control de calidad, FPS, formato y codificador.

## Tecnologías

- C# y WPF sobre .NET 10.
- FFmpeg integrado como proceso independiente.
- Captura de pantalla mediante gdigrab (primera implementación).
- AMD AMF como primera ruta de codificación por hardware.
- NAudio para enumeración y futura captura de audio.

## Estado

- [x] Interfaz principal.
- [x] Detección y selección de monitores.
- [x] Vista previa de monitor.
- [x] Descarga automática de FFmpeg LGPL durante la compilación.
- [x] Preparación de FFmpeg dentro de la carpeta de publicación.
- [x] Grabación de pantalla con selección de resolución, FPS, formato y encoder.
- [x] Pausar, reanudar y detener.
- [ ] Captura y mezcla de audio del sistema y micrófono.
- [ ] Captura moderna mediante Windows Graphics Capture.
- [ ] Detección automática de encoders disponibles y perfiles de calidad.
- [ ] Escenas y fuentes múltiples.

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

La primera ruta de grabación usa captura GDI/ gdigrab y graba vídeo sin audio. El mezclador ya detecta dispositivos, pero la captura de audio todavía está pendiente. La selección de encoder se ofrece en la interfaz; el equipo debe disponer del encoder y controlador correspondiente.

## Licencia de Viche Studio

Licencia pendiente de definir.
