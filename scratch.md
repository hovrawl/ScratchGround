# Application Rendering Overview

## Goal

Build a barebones .NET application targeting Windows, with a custom-rendered interface and precise control over visual presentation and animation. The application will display generic **elements**, without relying on a conventional UI framework for layout or rendering.

## Intended Architecture

- **Windowing:** Use a native Windows window.
- **Layout:** Use Clay or a compatible implementation to calculate element geometry.
- **Rendering:** Pass renderer-neutral drawing commands to a separate rendering service.
- **Composition:** Use the Windows composition layer to manage visual trees, transforms, opacity, clipping, stacking, and animation.
- **Interaction:** Handle input and hit-testing separately, keeping them aligned with the displayed visuals.

## Visual and Animation Goals

Support custom summon and dismiss animations, including controlled stretching, squishing, translation, scaling, fading, and easing. Animation should be independent of layout: layout provides resting geometry, while animation modifies how elements are presented over time.

## Current Technology Direction

- Explore **Windows Composition / the Visual Layer** for retained visuals and animation.
- Evaluate **Direct2D and DirectWrite**, potentially through Vortice, for Windows-native drawing and text.
- Keep **Skia** as a possible alternative for drawing, with the option to compare it against the native rendering path.
- Avoid committing to a full UI framework; bindings and rendering libraries do not replace layout, interaction, or application-level animation design.

## Design Principle

Keep layout, rendering, composition, animation, and interaction as distinct responsibilities. This should preserve flexibility to change the rendering backend without changing the layout model or the application’s visual behavior.
