# Componentes de terceros

SC Telemetry incluye o descarga estos componentes, cada uno con su propia licencia:

| Componente | Uso | Licencia |
|---|---|---|
| [Google.Protobuf](https://github.com/protocolbuffers/protobuf) (`Assets/Plugins/Grpc`) | Mensajes de la API del juego | BSD-3-Clause |
| [Grpc.Net.Client, Grpc.Net.Common, Grpc.Core.Api](https://github.com/grpc/grpc-dotnet) (`Assets/Plugins/Grpc`) | Cliente gRPC | Apache-2.0 |
| Microsoft.Extensions.Logging.Abstractions, System.Diagnostics.DiagnosticSource, System.IO.Pipelines, System.Runtime.CompilerServices.Unsafe (`Assets/Plugins/Grpc`) | Dependencias de gRPC | MIT |
| [YetAnotherHttpHandler](https://github.com/Cysharp/YetAnotherHttpHandler) (paquete de Unity, se descarga al abrir el proyecto) | HTTP/2 para gRPC en Unity | MIT |
| Unity | Motor | [Unity Terms of Service](https://unity.com/legal) |

Los esquemas de `Protos/` describen la API local de telemetría de Star Citizen; se obtienen del propio juego con
`Tools/ProtoDump` para poder leer esa API. Star Citizen® es una marca registrada de Cloud Imperium Rights LLC.
