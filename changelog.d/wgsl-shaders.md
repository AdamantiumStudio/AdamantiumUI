### Added

- The UI effects compile to WGSL for WebGPU too (`AdamantiumShaderTargets` with `Wgsl`), while their SPIR-V for Vulkan
  stays as it was. What differs between the two is written once in `Includes/TargetModel.fxh`: on WebGPU a pointer is
  an offset into one storage buffer, and a color in four bytes is unpacked from a `uint`.
