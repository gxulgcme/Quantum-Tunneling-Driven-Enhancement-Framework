Project Composition and Dependencies for XRayTechnology.QuantumTunnelEnhancerAccrossDR_CR

1. Project Overview
The project is a .NET 8.0 console application developed in C#. Its primary objective is to enhance 16-bit grayscale X-ray images, specifically in Digital Radiography (DR) and Computed Radiography (CR) formats (DICOM/DICONDE), utilizing algorithms inspired by quantum tunneling theory. The application implements both single-scale and multi-scale enhancement techniques, followed by quantitative image quality assessment. The processed images and corresponding metrics are saved as output.

2. Project Configuration and Dependencies
The project configuration is defined in the XRayTechnology.QuantumTunnelEnhancerAccrossDR_CR.csproj file. Key properties include targeting .NET 8.0, enabling implicit usings, disabling nullable reference types, allowing unsafe code blocks, and setting a base output directory.

The project relies on three primary NuGet packages:

fo-dicom.NetCore (v4.0.8): Facilitates the reading, writing, and manipulation of DICOM format medical images, including pixel data extraction and dataset reconstruction.

MiniExcel (v2.0.0-preview.2): Provides a lightweight API for exporting computed image quality metrics into Excel files for analysis and reporting.

OpenCvSharp4.Windows (v4.11.0.20250507): Offers .NET bindings for the OpenCV computer vision library, enabling core image processing operations such as matrix manipulation, convolution filtering, and normalization.

The project also includes a collection of test DICONDE image files in TestedDICOM\CR and TestedDICOM\DR subdirectories. These files are configured to be copied to the output directory during the build process to facilitate testing. Corresponding output directories (CR-outputs, sDR-output) are defined as part of the project structure.

3. Core Component Descriptions
The application's logic is distributed across several C# source files, each with a distinct responsibility.

IntPtrExtensions.cs
This static utility class provides a set of extension methods for converting managed arrays of primitive C# data types (sbyte, byte, short, ushort, int, uint, float, double) into unmanaged IntPtr pointers. It employs unsafe code and the fixed statement to pin the managed arrays in memory, obtain their starting address, and return it as an IntPtr. This functionality is crucial for facilitating efficient data exchange between managed .NET code and unmanaged or native libraries that require direct memory access.

ImageMetricsCalculatorCPU.cs
This class is dedicated to the quantitative evaluation of image quality, specifically for 16-bit grayscale images. It provides CPU-based implementations of standard image fidelity and clarity metrics:

Peak Signal-to-Noise Ratio (PSNR): Computes the ratio between the maximum possible power of a signal and the power of corrupting noise, serving as a classic measure of reconstruction fidelity.

Structural Similarity Index (SSIM): Assesses the perceptual similarity between two images by comparing luminance, contrast, and structure, providing a more human-visual-system-aligned metric than PSNR.

Spatial Frequency (SF): Calculates the overall gradient activity within an image, serving as an indicator of its sharpness and detail level by combining horizontal and vertical frequency components.
The ComputeAllMetrics method consolidates these calculations, returning a tuple containing PSNR, SSIM, and the SF values for both the original and processed images.

QuantumTunnelEnhancerCPU.cs
This is the core algorithmic component of the application. It implements image enhancement techniques based on a conceptual model of quantum tunneling. The class contains two main public enhancement methods:

SinglescaleEnhanceXRay16BitsGrayscaleImage: Applies a single-scale quantum field renormalization algorithm to a 16-bit grayscale image. The process involves normalizing the image, computing first and second-order gradient matrices using Scharr and Laplacian operators, calculating a quantum tunneling probability per pixel based on these gradients and a potential energy function, and applying this probability to enhance image details, particularly in edge regions.

MultiscaleEnhanceXRay16BitsGrayscaleImage: Extends the concept by applying the enhancement algorithm across multiple scales. It iteratively applies the tunneling enhancement with varying intensity factors at each scale, then performs a weighted fusion of the results from different scales to capture and enhance details across various spatial frequencies.
The class also provides two extension methods for DicomImage objects: EnhanceBySinglescaleQuantumFieldRenormalization and EnhanceByMultiscaleQuantumFieldRenormalization. These methods handle the conversion of DICOM pixel data into OpenCV Mat objects, perform necessary pre-processing (such as photometric interpretation inversion from negative to positive), invoke the respective enhancement algorithms, and reconstruct a new DicomImage dataset with the enhanced pixel data. These methods return a tuple containing the original OpenCV matrix, the enhanced OpenCV matrix, and the new DicomImage object.

Program.cs
This file contains the entry point (Main method) and orchestrates the batch processing workflow. It defines a data model class, ImageQualityMetrics, to store assessment results (filename, dimensions, processing time, PSNR, SSIM, Spatial Frequency). The main program logic executes four sequential batch processing routines:

Processes all CR images using the single-scale enhancement algorithm.
Processes all DR images using the single-scale enhancement algorithm.
Processes all CR images using the multi-scale enhancement algorithm.
Processes all DR images using the multi-scale enhancement algorithm.
For each batch, it performs the following steps:
Configures input, output, and Excel report paths.

Calls either BatchProcessDicomFilesWithSinglescaleQuantumFieldRenormalization or BatchProcessDicomFilesWithMultiscaleQuantumFieldRenormalization.

These batch methods iterate through all DICOM/DICONDE files in the specified input directory, invoke the corresponding DICOM processing function (ProcessDicomFileWithSinglescaleQuantumFieldRenormalization or ProcessDicomFileWithMultiscaleQuantumFieldRenormalization), which in turn calls the enhancement extension methods from QuantumTunnelEnhancerCPU and the metrics calculator from ImageMetricsCalculatorCPU.

Saves the enhanced DICOM file to the output directory.

Collects all computed metrics and exports them to an Excel file via the SaveResultsToExcel method using the MiniExcel library.
Progress and any errors are reported to the console during execution.

4. Architectural Flow
The application follows a sequential pipeline: DICOM Image Input → Pixel Data Extraction & Conversion → (Optional Inversion) → Quantum Tunneling Enhancement (Single/Multi-scale) → DICOM Dataset Reconstruction → Enhanced Image Output. In parallel, the original and enhanced image matrices are compared using the ImageMetricsCalculatorCPU to generate objective quality metrics, which are subsequently aggregated and persisted to disk in an Excel format. The design supports batch processing for experimental evaluation across datasets of DR and CR images.