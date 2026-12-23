# Viche Studio

Grabador de pantalla para Windows, ligero, potente y configurable, con codificación por hardware y objetivo de hasta 120 FPS.

Viche Studio es un proyecto independiente inspirado en los flujos de trabajo de OBS Studio, con una interfaz simplificada y centrada en la grabación local. No está afiliado a OBS Project.

## Objetivo

Crear una aplicación de escritorio para Windows que permita grabar pantalla, ventanas y juegos, con control de calidad, FPS, formato y codificador.

## Tecnologías

- C# y WPF
- .NET 10
- FFmpeg para captura, codificación y muxing
- Windows Graphics Capture como backend de captura previsto
- AMD AMF como primera ruta de codificación por hardware
- Compatibilidad futura con NVIDIA NVENC, Intel Quick Sync y x264

## Estado del proyecto

**Fase inicial:** estructura de la aplicación e interfaz principal.

### Hoja de ruta

1. Interfaz principal y configuración base.
2. Selección de monitor y fuente de captura.
3. Grabación funcional con FFmpeg y AMD AMF.
4. Pausar, reanudar y detener grabaciones.
5. Mezclador de audio del sistema y micrófono.
6. Perfiles de calidad, formatos y codificadores.
7. Estadísticas, escenas y fuentes múltiples.

## Requisitos de desarrollo

- Windows 10/11
- Visual Studio 2022 o .NET 10 SDK
- FFmpeg (se integrará/configurará durante las siguientes etapas)

## Compilar

Desde la carpeta del proyecto:

```powershell
dotnet build VicheStudio.sln -c Release
```

## Licencia

Licencia pendiente de definir.
