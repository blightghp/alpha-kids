# ADR-0001: Clean Architecture with .NET 9 and Raylib-cs

* **Status**: Accepted
* **Date**: 2026-12-05

## Context
Alpha Kids must be written in C#, support rich 2D and 3D animations at 60 fps on standard school/home Windows
PCs, remain lightweight to distribute, and keep its adaptive literacy algorithms rigorously unit-tested.

## Decision
1. Target **.NET 9** (`net9.0`) with **Clean Architecture** separating `Domain`, `Application`, `Infrastructure`,
   and `Game`.
2. Use **Raylib-cs 8.1.0** for rendering, input, 2D vector primitives, 3D camera/meshes, and audio output.
3. Render at a supersampled fixed virtual resolution (**1280×720** at `1.5×` render scale) letterboxed into
   any resizable window.

## Consequences
* **Pros**: Single `dotnet build` / `dotnet test` workflow with no external IDE/editor toolchain required;
  instant startup; native 2D + 3D in one API; domain tests run in milliseconds headless.
* **Cons**: UI widgets and 2D vector illustrations must be built in code (addressed by ADR-0003).
