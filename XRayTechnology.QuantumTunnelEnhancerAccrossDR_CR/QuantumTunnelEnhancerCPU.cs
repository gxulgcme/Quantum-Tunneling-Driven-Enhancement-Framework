using System.Runtime.InteropServices;
using Dicom;
using Dicom.Imaging;
using Dicom.Imaging.Render;
using Dicom.IO;
using Dicom.IO.Buffer;
using OpenCvSharp;

namespace XRayTechnology.QuantumTunnelEnhancerAccrossDR_CR
{
    /// <summary>
    /// Implements detail enhancement for 16-bit grayscale X-ray images based on quantum tunneling effect
    /// Physical Principle: Simulates quantum particle tunneling behavior through potential barriers, enhancing signal penetration in regions with sharp gradient variations
    /// Mathematical Foundation: Probability-weighted model based on Scharr gradient operator, Laplacian second-order gradient, and potential energy function
    /// </summary>
    public static class QuantumTunnelEnhancerCPU
    {
        /// <summary>
        /// Scharr horizontal gradient convolution kernel
        /// Computational Principle: x-direction derivative template of Scharr operator for vertical edge detection, offering better rotational symmetry than Sobel operator
        /// Mathematical Form: G_x = [-3, 0, 3; -10, 0, 10; -3, 0, 3] * I
        /// Physical Significance: Computes intensity change rate along x-direction, corresponding to vertical edge detection
        /// Advantage: Scharr demonstrates superior rotational invariance compared to Sobel operator
        /// </summary>
        private static readonly Mat Kx = Mat.FromPixelData(3, 3, MatType.CV_32F, new float[] { -3, 0, 3, -10, 0, 10, -3, 0, 3 });

        /// <summary>
        /// Scharr vertical gradient convolution kernel  
        /// Computational Principle: y-direction derivative template of Scharr operator for horizontal edge detection
        /// Mathematical Form: G_y = [-3, -10, -3; 0, 0, 0; 3, 10, 3] * I
        /// Physical Significance: Computes intensity change rate along y-direction, corresponding to horizontal edge detection
        /// Advantage: Scharr demonstrates superior rotational invariance compared to Sobel operator
        /// </summary>
        private static readonly Mat Ky = Mat.FromPixelData(3, 3, MatType.CV_32F, new float[] { -3, -10, -3, 0, 0, 0, 3, 10, 3 });

        /// <summary>
        /// Main function for X-ray image detail enhancement based on quantum tunneling effect
        /// Function: Performs normalization, quantum tunneling enhancement, and denormalization on 16-bit X-ray images
        /// Computational Principle: Linearly maps 16-bit image to [0,1] interval, applies quantum tunneling enhancement algorithm, then remaps to 16-bit range
        /// Parameter: inputImage - Input image (16-bit unsigned grayscale image)
        /// Return Value: Enhanced 16-bit unsigned integer grayscale image
        /// Mathematical Basis: Normalization ensures algorithm operates within unified dimensional framework, preventing numerical overflow
        /// </summary>
        /// <param name="inputImage">Input image (16-bit unsigned grayscale image)</param>
        /// <param name="enhanceFactor">Enhancement factor, larger values produce stronger enhancement effects</param>
        /// <returns>Enhanced 16-bit unsigned integer grayscale image</returns>
        public static Mat SinglescaleEnhanceXRay16BitsGrayscaleImage(Mat inputImage, float enhanceFactor)
        {
            // Input validation: Ensures input image is non-empty and in 16-bit unsigned integer format
            // Mathematical necessity: Algorithm design requires specific numerical range and data type for input data
            if (inputImage.Empty() || inputImage.Depth() != MatType.CV_16U)
                throw new ArgumentException("Input must be a 16-bit grayscale image");

            // Image normalization: Linearly maps 16-bit pixel values to [0,1] interval
            // Mathematical formula: I_norm = (I_original - min(I)) / (max(I) - min(I))
            // Purpose: Unifies data scale for subsequent floating-point operations
            Mat I_norm = new Mat();//Normalized image of original image
            Cv2.Normalize(inputImage, I_norm, 0.0, 1.0, NormTypes.MinMax, MatType.CV_32F);

            // Computes normalized gradient energy (first and second-order gradients)
            // Function: Computes first-order gradient magnitude (x and y directions) and second-order gradient (Laplacian)
            // Computational Principle: Uses Scharr operator to compute gradients in x and y directions, Laplacian operator for second-order gradient
            Mat[] gradientMatrices = ComputeGradientMatrices(I_norm);

            // Applies quantum tunneling enhancement algorithm
            // Physical Principle: Simulates quantum particle tunneling probability through potential barriers, enhancing signal penetration in regions with sharp gradient variations
            Mat enhancedField = ApplyQuantumTunneling(
                   I_norm,//Normalized image of original image
                   gradientMatrices[0],//G_xnorm
                   gradientMatrices[1],//G_ynorm
                   gradientMatrices[2],//G_xxnorm
                   gradientMatrices[3],//G_yynorm
                   gradientMatrices[4],//G_xynorm
                   enhanceFactor);

            // Denormalization: Maps enhanced [0,1] floating-point values back to 16-bit integer range [0,65535]
            // Mathematical formula: I_output = I_enhanced × 65535
            Mat output = new Mat();
            Cv2.Normalize(enhancedField, output, 0.0, ushort.MaxValue, NormTypes.MinMax, MatType.CV_16U);

            // Resource release: Prevents memory leaks
            foreach (var gradientMatrix in gradientMatrices)
            {
                gradientMatrix.Dispose();
            }
            I_norm.Dispose();
            enhancedField.Dispose();

            return output;
        }

        /// <summary>
        /// Multiscale quantum tunneling enhancement algorithm
        /// Function: Achieves finer image enhancement through multi-scale spatial analysis
        /// Computational Principle: Applies quantum tunneling enhancement at different scales, then weighted fusion of results from each scale
        /// Parameter: inputImage - Input image (16-bit unsigned grayscale image)
        /// Parameter: scaleCount - Total number of scales, determines granularity levels of analysis
        /// Return Value: Enhanced 16-bit unsigned integer grayscale image
        /// Mathematical Basis: Multiscale analysis captures image features at different spatial frequencies
        /// </summary>
        /// <param name="originalImage">Input image (16-bit unsigned grayscale image)</param>
        /// <param name="scaleCount">Total number of scales</param>
        /// <returns>Enhanced 16-bit unsigned integer grayscale image</returns>
        public static Mat MultiscaleEnhanceXRay16BitsGrayscaleImage(Mat originalImage, int scaleCount)
        {
            // Input validation: Ensures input image is non-empty and in 16-bit unsigned integer format
            if (originalImage.Empty() || originalImage.Depth() != MatType.CV_16U)
                throw new ArgumentException("Input must be a 16-bit grayscale image");

            // Image normalization: Linearly maps 16-bit pixel values to [0,1] interval
            // Mathematical formula: I_norm = (I_original - min(I_original)) / (max(I_original) - min(I_original))
            Mat I_norm = new Mat();//Normalized image of original image
            Cv2.Normalize(originalImage, I_norm, 0.0, 1.0, NormTypes.MinMax, MatType.CV_32F);

            // Initializes accumulation field: Stores weighted sum of multiscale enhancement results
            Mat accumulativeField = Mat.Zeros(I_norm.Size(), I_norm.Type());
            Mat currentScaleField = null;

            // Computes normalized gradient energy (first and second-order gradients)
            //gradientMatrices is an array containing 5 normalized gradient matrices [G_xnorm, G_ynorm, G_xxnorm, G_yynorm, G_xynorm]
            Mat[] gradientMatrices = ComputeGradientMatrices(I_norm);

            // Multiscale loop: Applies quantum tunneling enhancement at different scales
            for (int scaleIndex = 0; scaleIndex < scaleCount; scaleIndex++)
            {
                // Computes enhancement factor for current scale: Linearly increasing enhancement intensity
                // Mathematical formula: factor = 1.0f - Math.Exp(-(scaleIndex + 1)
                float enhanceFactor = (float)(1.0f - Math.Exp(-(scaleIndex + 1)));

                // Applies quantum tunneling enhancement algorithm
                Mat enhancedField = ApplyQuantumTunneling(
                    I_norm,//Normalized image of original image
                    gradientMatrices[0],//G_xnorm
                    gradientMatrices[1],//G_ynorm
                    gradientMatrices[2],//G_xxnorm
                    gradientMatrices[3],//G_yynorm
                    gradientMatrices[4],//G_xynorm
                    enhanceFactor);

                // Multiscale result fusion: Computes differences between current and previous scales, weighted accumulation
                // Mathematical Principle: Captures detail information at different spatial frequencies through inter-scale differences
                accumulativeField += (currentScaleField == null ? (I_norm - enhancedField) : (currentScaleField - enhancedField)) * 1.0f / (float)(scaleCount - scaleIndex);

                // Resource management: Releases enhancement results from previous scale
                if (currentScaleField != null)
                {
                    currentScaleField.Dispose();
                }
                currentScaleField = enhancedField;
            }

            // Releases gradient matrix resources
            foreach (var gradientMatrix in gradientMatrices)
            {
                gradientMatrix.Dispose();
            }

            // Adds last scale's enhancement result to accumulation field
            if (currentScaleField != null)
            {
                accumulativeField += currentScaleField;
                currentScaleField.Dispose();
            }

            // Denormalization: Maps accumulation field back to 16-bit integer range
            Mat output = new Mat();
            Cv2.Normalize(accumulativeField, output, 0.0, ushort.MaxValue, NormTypes.MinMax, MatType.CV_16U);

            // Resource release
            I_norm.Dispose();
            accumulativeField.Dispose();

            return output;
        }

        /// <summary>
        /// Applies quantum tunneling enhancement
        /// Function: Performs pixel-level enhancement based on gradient energy for normalized image
        /// Computational Principle: Parallel computation of gradient energy for each normalized pixel → tunneling probability calculation → enhancement application
        /// Physical Basis: Simulates quantum tunneling phenomenon, enhancing signal penetration in regions with sharp gradient variations
        /// Mathematical Procedure: Independently computes gradient energy for each pixel, calculates tunneling probability based on weighted model, applies probabilistic enhancement
        /// </summary>
        /// <param name="I_norm">Normalized image of original image</param>
        /// <param name="G_xnorm">Normalized first-order gradient matrix along x-direction</param>
        /// <param name="G_ynorm">Normalized first-order gradient matrix along y-direction</param>
        /// <param name="G_xxnorm">Normalized second-order gradient matrix along x-direction</param>
        /// <param name="G_yynorm">Normalized second-order gradient matrix along y-direction</param>
        /// <param name="G_xynorm">Normalized second-order mixed gradient matrix</param>
        /// <param name="enhanceFactor">Enhancement factor (0-1)</param>
        /// <returns>Enhanced floating-point image matrix</returns>
        private static unsafe Mat ApplyQuantumTunneling(
            Mat I_norm,
            Mat G_xnorm,
            Mat G_ynorm,
            Mat G_xxnorm,
            Mat G_yynorm,
            Mat G_xynorm,
            float enhanceFactor)
        {
            // Creates result matrix: Clones input quantum field as enhancement foundation
            Mat result = I_norm.Clone();
            int rows = I_norm.Rows;
            int cols = I_norm.Cols;

            // Obtains data pointers for all matrices: Uses unsafe code for direct memory access to improve performance
            float* quantumPtr = (float*)I_norm.Data.ToPointer();
            float* resultPtr = (float*)result.Data.ToPointer();

            // Obtains gradient matrix pointer array: Facilitates rapid access to gradient components
            float*[] gradientPtrs = new float*[5];
            gradientPtrs[0] = (float*)G_xnorm.Data.ToPointer();
            gradientPtrs[1] = (float*)G_ynorm.Data.ToPointer();
            gradientPtrs[2] = (float*)G_xxnorm.Data.ToPointer();
            gradientPtrs[3] = (float*)G_yynorm.Data.ToPointer();
            gradientPtrs[4] = (float*)G_xynorm.Data.ToPointer();

            // Computes step size (bytes per row divided by element size): For row offset calculation
            long quantumStep = I_norm.Step() / sizeof(float);
            long resultStep = result.Step() / sizeof(float);
            long[] gradientSteps = new long[5];
            gradientSteps[0] = G_xnorm.Step() / sizeof(float);
            gradientSteps[1] = G_ynorm.Step() / sizeof(float);
            gradientSteps[2] = G_xxnorm.Step() / sizeof(float);
            gradientSteps[3] = G_yynorm.Step() / sizeof(float);
            gradientSteps[4] = G_xynorm.Step() / sizeof(float);

            // Parallel processing for each pixel: Utilizes multi-core processors to improve computational efficiency
            //Applies tunneling effect processing to each normalized pixel
            Parallel.For(0, rows, i =>
            {
                // Computes starting pointer position for current row: Optimizes memory access pattern
                long quantumRowOffset = i * quantumStep;
                long resultRowOffset = i * resultStep;
                long[] gradientRowOffsets = new long[5];
                for (int k = 0; k < 5; k++)
                {
                    gradientRowOffsets[k] = i * gradientSteps[k];
                }
                // Iterates through all columns in current row, applies tunneling effect processing to each normalized pixel
                for (int j = 0; j < cols; j++)
                {
                    //Reads normalized pixel value (p_norm)
                    //quantumPtr (I_norm) is the normalized image
                    float p_norm = quantumPtr[quantumRowOffset + j];

                    //Reads normalized first-order gradient along X-direction (d_xnorm)
                    //gradientPtrs[0] is memory address of normalized first-order gradient matrix along X-direction (G_xnorm)
                    float d_xnorm = gradientPtrs[0][gradientRowOffsets[0] + j];

                    //Reads normalized first-order gradient along Y-direction (d_ynorm)
                    //gradientPtrs[1] is memory address of normalized first-order gradient matrix along Y-direction (G_ynorm)
                    float d_ynorm = gradientPtrs[1][gradientRowOffsets[1] + j];

                    //Reads normalized second-order gradient along X-direction (d_xxnorm)
                    //gradientPtrs[2] is memory address of normalized second-order gradient matrix along X-direction (G_xxnorm)
                    float d_xxnorm = gradientPtrs[2][gradientRowOffsets[2] + j];

                    //Reads normalized second-order gradient along Y-direction (d_yynorm)
                    //gradientPtrs[3] is memory address of normalized second-order gradient matrix along Y-direction (G_yynorm)
                    float d_yynorm = gradientPtrs[3][gradientRowOffsets[3] + j];

                    //Reads normalized mixed second-order gradient (d_xynorm)
                    //gradientPtrs[4] is memory address of normalized mixed second-order gradient matrix (G_xynorm)
                    float d_xynorm = gradientPtrs[4][gradientRowOffsets[4] + j];

                    // Computes quantum tunneling probability: Based on gradient energy and potential energy function
                    float tunnelProbability = ComputeTunnelProbability(p_norm, d_xnorm, d_ynorm, d_xxnorm, d_yynorm, d_xynorm, enhanceFactor);

                    // Applies quantum enhancement: Applies tunneling probability to original pixel value
                    float enhanced = ApplyQuantumEnhancement(p_norm, tunnelProbability);

                    // Boundary protection and result writing: Ensures output values within valid range [0,1]
                    resultPtr[resultRowOffset + j] = Math.Max(0, Math.Min(1, enhanced));
                }
            });

            return result;
        }

        /// <summary>
        /// Computes gradient matrices (first and second-order gradients)
        /// Function: Computes first-order gradient components along x and y directions, and second-order Laplacian gradient, with normalization
        /// Return Value: Array containing five elements, [0] normalized first-order gradient matrix along x-direction, [1] normalized first-order gradient matrix along y-direction,
        ///         [2] normalized second-order gradient matrix along x-direction, [3] normalized second-order gradient matrix along y-direction, [4] normalized mixed second-order gradient matrix
        /// Mathematical Basis: Scharr operator provides better rotational symmetry, Laplacian operator provides curvature information
        /// Physical Significance: Quantifies edge strength, direction, and curvature variation information for each pixel in image
        /// </summary>
        /// <param name="I_norm">Normalized image of original image</param>
        /// <returns>Array containing 5 normalized gradient matrices [G_xnorm, G_ynorm, G_xxnorm, G_yynorm, G_xynorm]</returns>
        private static Mat[] ComputeGradientMatrices(Mat I_norm)
        {
            int rows = I_norm.Rows;
            int cols = I_norm.Cols;
            Mat[] fieldDerivatives = new Mat[5];

            // Computes first-order gradient matrix along x-direction (G_x): G_x = Kx * Inorm
            // Mathematical Principle: Discrete convolution operation, detects vertical edges, Scharr operator offers better rotational symmetry
            Cv2.Filter2D(I_norm, fieldDerivatives[0] = new Mat(), MatType.CV_32F, Kx);

            // Computes first-order gradient matrix along y-direction (G_y): G_y = Ky * Inorm  
            // Mathematical Principle: Discrete convolution operation, detects horizontal edges, Scharr operator offers better rotational symmetry
            Cv2.Filter2D(I_norm, fieldDerivatives[1] = new Mat(), MatType.CV_32F, Ky);

            // Computes second-order gradient matrix along x-direction (G_xx): G_xx = Kx * G_x
            // Mathematical Principle: Applies x-direction Scharr operator again to x-direction first-order gradient, obtains second-order derivative matrix along x-direction
            Cv2.Filter2D(fieldDerivatives[0], fieldDerivatives[2] = new Mat(), MatType.CV_32F, Kx);

            // Computes second-order gradient matrix along y-direction (G_yy): G_yy = Ky * G_y
            // Mathematical Principle: Applies y-direction Scharr operator again to y-direction first-order gradient, obtains second-order derivative matrix along y-direction
            Cv2.Filter2D(fieldDerivatives[1], fieldDerivatives[3] = new Mat(), MatType.CV_32F, Ky);

            // Computes mixed second-order gradient matrix (G_xy): G_xy = Ky * G_x
            // Mathematical Principle: Applies y-direction Scharr operator to x-direction first-order gradient, obtains mixed partial derivative matrix
            // Mathematical Equivalence: ∂²I/∂x∂y = ∂/∂y(∂I/∂x) = ∂/∂x(∂I/∂y)
            Cv2.Filter2D(fieldDerivatives[0], fieldDerivatives[4] = new Mat(), MatType.CV_32F, Ky);

            //Computes normalized first-order gradient matrix along x-direction (G_xnorm)
            // Normalization formula: G_xnorm = (G_x - min(G_x)) / (max(G_x) - min(G_x))
            Cv2.Normalize(fieldDerivatives[0], fieldDerivatives[0], 0, 1, NormTypes.MinMax);

            //Computes normalized first-order gradient matrix along y-direction (G_ynorm)
            // Normalization formula: G_ynorm = (G_y - min(G_y)) / (max(G_y) - min(G_y))
            Cv2.Normalize(fieldDerivatives[1], fieldDerivatives[1], 0, 1, NormTypes.MinMax);

            //Computes normalized second-order gradient matrix along x-direction (G_xxnorm)
            // Normalization formula: G_xxnorm = (G_xx - min(G_xx)) / (max(G_xx) - min(G_xx))
            Cv2.Normalize(fieldDerivatives[2], fieldDerivatives[2], 0, 1, NormTypes.MinMax);

            //Computes normalized second-order gradient matrix along y-direction (G_yynorm)
            // Normalization formula: G_yynorm = (G_yy - min(G_yy)) / (max(G_yy) - min(G_yy))
            Cv2.Normalize(fieldDerivatives[3], fieldDerivatives[3], 0, 1, NormTypes.MinMax);

            //Computes normalized mixed second-order gradient matrix (G_xynorm)
            // Normalization formula: G_xynorm = (G_xy - min(G_xy)) / (max(G_xy) - min(G_xy))
            Cv2.Normalize(fieldDerivatives[4], fieldDerivatives[4], 0, 1, NormTypes.MinMax);

            return fieldDerivatives;
        }

        /// <summary>
        /// Streamlined potential energy calculation method based on quantum mechanics principles
        /// Mathematical Foundation: Quantum potential field theory + image differential geometry
        /// Physical Principle: Treats pixel intensity as probability density, computes potential energy field in quantum mechanics
        /// Computational Steps:
        ///   1. Basic probability density term: Maps pixel intensity to quantum probability density
        ///   2. Core quantum potential energy term: Computes quantum potential based on Madelung transformation
        ///   3. Geometric feature term: Computes curvature anisotropy based on Hessian matrix eigenvalue analysis
        ///   4. Comprehensive potential energy term: Combines quantum potential and geometric potential
        ///   5. Adaptive normalization: Ensures output within reasonable range
        /// </summary>
        /// <param name="p_norm">Normalized pixel value of original image</param>
        /// <param name="d_xnorm">First-order gradient along x-direction</param>
        /// <param name="d_ynorm">First-order gradient along y-direction</param>
        /// <param name="d_xxnorm">Second-order gradient along x-direction</param>
        /// <param name="d_yynorm">Second-order gradient along y-direction</param>
        /// <param name="d_xynorm">Mixed second-order gradient</param>
        /// <returns>Potential energy value of normalized pixel in original image</returns>
        private static float ComputePotentialEnergy(float p_norm, float d_xnorm, float d_ynorm, float d_xxnorm, float d_yynorm, float d_xynorm)
        {
            // 1. Basic probability density term (quantum mechanics foundation)
            // Maps pixel intensity to probability density, ensures numerical stability
            // Physical Significance: In quantum mechanics, wave function modulus squared represents probability density
            float rho = Math.Max(p_norm, 1e-8f);

            // 2. Core quantum potential energy term (based on Madelung transformation)
            // Quantum potential formula: V_quantum = -∇²√ρ / √ρ
            // Expanded form: V_quantum = -[∇²ρ/(2ρ) - |∇ρ|²/(4ρ²)]
            // Physical Significance: Describes additional potential energy arising from wave nature in quantum systems
            float laplacian = d_xxnorm + d_yynorm;  // Laplacian operator: ∇²ρ = ∂²ρ/∂x² + ∂²ρ/∂y²
            float gradientSquared = d_xnorm * d_xnorm + d_ynorm * d_ynorm;  // Gradient magnitude squared: |∇ρ|²

            // Computes quantum potential: Based on quantum potential concept in Bohmian mechanics
            float q_core = -(0.5f * laplacian / rho - 0.25f * gradientSquared / (rho * rho));

            // 3. Geometric feature term (based on Hessian eigenvalue analysis)
            // Computes eigenvalues of Hessian matrix, characterizing image curvature
            // Hessian matrix: H = [d_xxnorm, d_xynorm; d_xynorm, d_yynorm]
            float traceH = d_xxnorm + d_yynorm;  // Trace of Hessian matrix
            float detH = d_xxnorm * d_yynorm - d_xynorm * d_xynorm;  // Determinant of Hessian matrix
            float discriminant = Math.Max(0, traceH * traceH - 4 * detH);  // Characteristic equation discriminant
            float lambda1 = (traceH + (float)Math.Sqrt(discriminant)) / 2;  // Maximum eigenvalue
            float lambda2 = (traceH - (float)Math.Sqrt(discriminant)) / 2;  // Minimum eigenvalue

            // Curvature anisotropy measure: Characterizes anisotropy degree of image structure
            // Mathematical formula: anisotropy = |λ1 - λ2| / (|λ1| + |λ2|)
            float c_anisotropy = 0f;
            float curvatureSum = Math.Abs(lambda1) + Math.Abs(lambda2);
            if (curvatureSum > 1e-8f)
            {
                c_anisotropy = Math.Abs(lambda1 - lambda2) / curvatureSum;
            }

            // 4. Comprehensive potential energy term
            // Total potential energy = Quantum potential + Geometric potential
            // Physical Significance: Comprehensive potential energy field combining quantum effects and geometric structure information
            float q_comprehensive = Math.Abs(q_core + c_anisotropy);

            // 5. Adaptive normalization, and return
            // Mathematical purpose: Ensures output within reasonable range, enhances numerical stability
            return q_comprehensive / (q_comprehensive + 1e-8f);
        }

        /// <summary>
        /// Computes quantum tunneling transmission probability
        /// Simulates quantum ability to tunnel through potential barriers based on intrinsic potential energy
        /// Physical Principle: Computes tunneling probability based on Wentzel-Kramers-Brillouin (WKB) approximation
        /// Mathematical Foundation: Exponential decay model, tunneling probability ∝ exp(-barrier strength)
        /// Computational Steps:
        ///   1. Computes comprehensive potential energy term
        ///   2. Computes first and second-order barrier strengths
        ///   3. Computes tunneling probability based on exponential function
        ///   4. Implements boundary protection
        /// </summary>
        /// <param name="p_norm">Pixel value of normalized image</param>
        /// <param name="d_xnorm">First-order gradient along x-direction of normalized pixel</param>
        /// <param name="d_ynorm">First-order gradient along y-direction of normalized pixel</param>
        /// <param name="d_xxnorm">Second-order gradient along x-direction of normalized pixel</param>
        /// <param name="d_yynorm">Second-order gradient along y-direction of normalized pixel</param>
        /// <param name="d_xynorm">Second-order gradient of normalized pixel</param>
        /// <param name="enhanceFactor">Detail enhancement factor, range 0-1, larger values indicate stronger enhancement capability</param>
        /// <returns>Quantum tunneling transmission probability of normalized pixel in original image (0-1 range)</returns>
        private static float ComputeTunnelProbability(float p_norm, float d_xnorm, float d_ynorm, float d_xxnorm, float d_yynorm, float d_xynorm, float enhanceFactor)
        {
            // Computes comprehensive potential energy term: Based on quantum mechanics and differential geometry principles
            float potentialEnergy = ComputePotentialEnergy(p_norm, d_xnorm, d_ynorm, d_xxnorm, d_yynorm, d_xynorm);

            // First-order barrier: Barrier strength based on gradient magnitude
            // Physical Significance: Higher gradients correspond to higher barriers, lower tunneling probability
            float firstOrderPotentialBarrier = enhanceFactor * (float)Math.Sqrt(d_xnorm * d_xnorm + d_ynorm * d_ynorm);

            // Second-order barrier: Barrier strength based on second-order gradient magnitude
            // Physical Significance: Higher curvature corresponds to higher barriers, lower tunneling probability
            float secondOrderPotentialBarrier = enhanceFactor * (float)Math.Sqrt(d_xxnorm * d_xxnorm + d_yynorm * d_yynorm + 2 * d_xynorm * d_xynorm);

            // Computes tunneling probability based on exponential function
            // Mathematical formula: P_tunnel = exp(potential - barrier1 - barrier2)
            // Physical Principle: Tunneling probability calculation under WKB approximation
            float tunnelProbability = (float)Math.Exp(potentialEnergy - firstOrderPotentialBarrier - secondOrderPotentialBarrier);

            // Implements boundary protection (0-1 range), and returns probability value
            // Mathematical necessity: Ensures probability value within valid range
            return Math.Max(0, Math.Min(1, tunnelProbability));
        }

        /// <summary>
        /// Applies quantum enhancement
        /// Function: Applies tunneling probability to original pixel value for enhancement
        /// Computational Principle: Linear enhancement model, multiplies original pixel value with tunneling probability
        /// Parameter: p_norm - Original pixel value (0-1 range), tunnelProbability - Quantum tunneling transmission probability (0-1 range)
        /// Return Value: Enhanced pixel value (0-1 range)
        /// Mathematical Formula: enhancedPixel = p_norm × tunnelProbability
        /// Physical Significance: Enhances signal strength in regions with high tunneling probability (edges and details)
        /// Enhancement Mechanism: High gradient regions receive higher enhancement factors, low gradient regions receive lower enhancement
        /// </summary>
        /// <param name="p_norm">Original pixel value (0-1 range)</param>
        /// <param name="tunnelProbability">Quantum tunneling transmission probability (0-1 range)</param>
        /// <returns>Enhanced pixel value (0-1 range)</returns>
        private static float ApplyQuantumEnhancement(float p_norm, float tunnelProbability)
        {
            // Applies enhancement: Multiplies original pixel value with tunneling probability
            // Computational Principle: Linear enhancement model
            // Mathematical Formula: enhancedPixel = p_norm × tunnelProbability
            // Physical Significance: Enhances signal strength in regions with high tunneling probability (edges and details)
            // Enhancement Effect: Pronounced enhancement in edge regions (high gradients), weaker enhancement in flat regions
            float enhancedPixel = p_norm * tunnelProbability;
            return enhancedPixel;
        }

        /// <summary>
        /// Entry point for DICOM image quantum field enhancement
        /// Function: Performs quantum field enhancement processing on DICOM format X-ray images
        /// Computational Principle: Converts DICOM pixel data to OpenCV format, applies enhancement algorithm, converts back to DICOM format
        /// Parameter: dicomImage - DICOM image object
        /// Return Value: Tuple containing unenhanced image, enhanced image, and DICOM image object
        /// Processing Pipeline:
        ///   1. Extracts DICOM pixel data and converts to OpenCV matrix format
        ///   2. Performs positive/negative inversion (X-ray images typically negative)
        ///   3. Applies single-scale quantum tunneling enhancement
        ///   4. Reconstructs DICOM dataset and pixel data
        ///   5. Returns processing result triple
        /// </summary>
        /// <param name="dicomImage">DICOM image object</param>
        /// <returns>Tuple containing unenhanced image, enhanced image, and DICOM image object</returns>
        public static (Mat, Mat, DicomImage) EnhanceBySinglescaleQuantumFieldRenormalization(this DicomImage dicomImage, float enhanceFactor = 0.5f)
        {
            // Extracts DICOM pixel data: Uses FellowOakDicom library's pixel data factory
            var quantumFieldPixelValues = PixelDataFactory.Create(dicomImage.PixelData, 0).Rescale(dicomImage.Scale);

            // Validates pixel data type: Ensures 16-bit grayscale pixel data
            if (quantumFieldPixelValues is not GrayscalePixelDataU16 dicomImagePixels)
                return (new Mat(), new Mat(), default(DicomImage));

            int width = dicomImage.Width;
            int height = dicomImage.Height;

            // Converts DICOM pixel data to OpenCV matrix
            Mat unenhancedUshortImage = Mat.FromPixelData(dicomImage.Height, dicomImage.Width, MatType.CV_16UC1, dicomImagePixels.Data);

            // Performs positive/negative inversion on original X-ray grayscale image, converts to positive for external comparative analysis
            // Physical Principle: In X-ray imaging, high-density tissues absorb more radiation, appearing as darker regions (negative)
            // Medical Standard: Typically converts images to positive format for display and analysis
            unsafe
            {
                ushort* unenhancedUshortImageData = (ushort*)unenhancedUshortImage.Data;
                // Parallel processing for pixel value inversion: Improves processing efficiency
                Parallel.For(0, height, y =>
                {
                    int rowStart = y * width;
                    for (int x = 0; x < width; x++)
                    {
                        int index = rowStart + x;
                        // Pixel value inversion: ushort.MaxValue - value
                        // Mathematical formula: I_positive = I_max - I_negative
                        unenhancedUshortImageData[index] = (ushort)(ushort.MaxValue - unenhancedUshortImageData[index]);
                    }
                });
            }

            // Applies single-scale quantum tunneling enhancement algorithm
            Mat enhancedUshortImage = SinglescaleEnhanceXRay16BitsGrayscaleImage(unenhancedUshortImage, enhanceFactor);

            // Uses pinned memory array: Ensures data不被垃圾回收器移动 during unmanaged code access
            using (PinnedByteArray pinnedArray = new PinnedByteArray(enhancedUshortImage.Cols * enhancedUshortImage.Rows * sizeof(ushort)))
            {
                // Copies enhanced image data to pinned memory
                Marshal.Copy(enhancedUshortImage.Data, pinnedArray.Data, 0, pinnedArray.Count);

                // DICOM dataset reconstruction: Creates new DICOM dataset
                DicomDataset dataset = new DicomDataset();

                // Positive/negative setting, experimental input images are negative, all converted to positive (Monochrome2)
                // DICOM Standard: Monochrome2 indicates increasing pixel values represent increasing brightness (positive)
                dataset.Add(DicomTag.PhotometricInterpretation, PhotometricInterpretation.Monochrome2.Value);
                dataset.Add(DicomTag.Rows, (ushort)enhancedUshortImage.Rows);
                dataset.Add(DicomTag.Columns, (ushort)enhancedUshortImage.Cols);
                dataset.Add(DicomTag.BitsAllocated, (ushort)16);
                dataset.Add(DicomTag.SOPClassUID, "1.2.840.10008.5.1.4.1.1.2");  // CT Image Storage
                dataset.Add(DicomTag.SOPInstanceUID, "1.2.840.10008.5.1.4.1.1.2.20181120090837121314");

                // DICOM pixel data configuration
                DicomPixelData quantumFieldPixelValueData = DicomPixelData.Create(dataset, true);
                quantumFieldPixelValueData.BitsStored = 16;
                quantumFieldPixelValueData.SamplesPerPixel = 1;
                quantumFieldPixelValueData.HighBit = 15;
                quantumFieldPixelValueData.PixelRepresentation = 0;  // Unsigned integer
                quantumFieldPixelValueData.PlanarConfiguration = 0;  // Planar configuration

                // Pixel data buffer setup
                MemoryByteBuffer buffer = new MemoryByteBuffer(pinnedArray.Data);
                quantumFieldPixelValueData.AddFrame(buffer);

                // Verifies successful pixel data addition and returns result
                if (dataset.GetDicomItem<DicomItem>(DicomTag.PixelData) != null)
                {
                    return (unenhancedUshortImage, enhancedUshortImage, new DicomImage(dataset));
                }
                else
                {
                    return (unenhancedUshortImage, enhancedUshortImage, default(DicomImage));
                }
            }
        }

        /// <summary>
        /// Entry point for DICOM image multiscale quantum field enhancement
        /// Function: Performs multiscale quantum field enhancement processing on DICOM format X-ray images
        /// Computational Principle: Converts DICOM pixel data to OpenCV format, applies multiscale enhancement algorithm, converts back to DICOM format
        /// Parameter: dicomImage - DICOM image object
        /// Return Value: Tuple containing unenhanced image, enhanced image, and DICOM image object
        /// Processing Pipeline:
        ///   1. Extracts DICOM pixel data and converts to OpenCV matrix format
        ///   2. Performs positive/negative inversion
        ///   3. Applies multiscale quantum tunneling enhancement
        ///   4. Reconstructs DICOM dataset and pixel data
        ///   5. Returns processing result triple
        /// Advantage: Multiscale analysis better preserves image details at different spatial frequencies
        /// </summary>
        /// <param name="dicomImage">DICOM image object</param>
        /// <param name="scaleCount">Total number of scales,its range is from 3 to 8, its default value is 5</param>
        /// <returns>Tuple containing unenhanced image, enhanced image, and DICOM image object</returns>
        public static (Mat, Mat, DicomImage) EnhanceByMultiscaleQuantumFieldRenormalization(this DicomImage dicomImage, int scaleCount = 5)
        {
            // Extracts DICOM pixel data
            var quantumFieldPixelValues = PixelDataFactory.Create(dicomImage.PixelData, 0).Rescale(dicomImage.Scale);

            // Validates pixel data type
            if (quantumFieldPixelValues is not GrayscalePixelDataU16 dicomImagePixels)
                return (new Mat(), new Mat(), default(DicomImage));

            int width = dicomImage.Width;
            int height = dicomImage.Height;

            // Converts DICOM pixel data to OpenCV matrix
            Mat unenhancedUshortImage = Mat.FromPixelData(dicomImage.Height, dicomImage.Width, MatType.CV_16UC1, dicomImagePixels.Data);

            // Performs positive/negative inversion on original X-ray grayscale image, converts to positive
            unsafe
            {
                ushort* unenhancedUshortImageData = (ushort*)unenhancedUshortImage.Data;
                // Parallel processing for pixel value inversion
                Parallel.For(0, height, y =>
                {
                    int rowStart = y * width;
                    for (int x = 0; x < width; x++)
                    {
                        int index = rowStart + x;
                        // Pixel value inversion: ushort.MaxValue - value
                        unenhancedUshortImageData[index] = (ushort)(ushort.MaxValue - unenhancedUshortImageData[index]);
                    }
                });
            }

            // Applies multiscale quantum tunneling enhancement algorithm
            Mat enhancedUshortImage = MultiscaleEnhanceXRay16BitsGrayscaleImage(unenhancedUshortImage, scaleCount);

            // Uses pinned memory array for enhanced image data processing
            using (PinnedByteArray pinnedArray = new PinnedByteArray(enhancedUshortImage.Cols * enhancedUshortImage.Rows * sizeof(ushort)))
            {
                Marshal.Copy(enhancedUshortImage.Data, pinnedArray.Data, 0, pinnedArray.Count);

                // DICOM dataset reconstruction
                DicomDataset dataset = new DicomDataset();

                // Positive/negative setting, converts to positive (Monochrome2)
                dataset.Add(DicomTag.PhotometricInterpretation, PhotometricInterpretation.Monochrome2.Value);
                dataset.Add(DicomTag.Rows, (ushort)enhancedUshortImage.Rows);
                dataset.Add(DicomTag.Columns, (ushort)enhancedUshortImage.Cols);
                dataset.Add(DicomTag.BitsAllocated, (ushort)16);
                dataset.Add(DicomTag.SOPClassUID, "1.2.840.10008.5.1.4.1.1.2");
                dataset.Add(DicomTag.SOPInstanceUID, "1.2.840.10008.5.1.4.1.1.2.20181120090837121314");

                // DICOM pixel data configuration
                DicomPixelData quantumFieldPixelValueData = DicomPixelData.Create(dataset, true);
                quantumFieldPixelValueData.BitsStored = 16;
                quantumFieldPixelValueData.SamplesPerPixel = 1;
                quantumFieldPixelValueData.HighBit = 15;
                quantumFieldPixelValueData.PixelRepresentation = 0;
                quantumFieldPixelValueData.PlanarConfiguration = 0;

                // Pixel data buffer setup
                MemoryByteBuffer buffer = new MemoryByteBuffer(pinnedArray.Data);
                quantumFieldPixelValueData.AddFrame(buffer);

                // Verifies and returns result
                if (dataset.GetDicomItem<DicomItem>(DicomTag.PixelData) != null)
                {
                    return (unenhancedUshortImage, enhancedUshortImage, new DicomImage(dataset));
                }
                else
                {
                    return (unenhancedUshortImage, enhancedUshortImage, default(DicomImage));
                }
            }
        }
    }
}