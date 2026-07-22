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
    /// Implements detail enhancement for 16-bit grayscale X-ray images based on quantum tunneling effect.
    /// Physical Principle: Simulates quantum particle tunneling behavior through potential barriers,
    /// enhancing signal penetration in regions with sharp gradient variations.
    /// Mathematical Foundation: Probability-weighted model based on Scharr gradient operator,
    /// Laplacian second-order gradient, and potential energy function.
    /// </summary>
    public static class QuantumTunnelEnhancerCPU
    {
        /// <summary>
        /// Scharr horizontal gradient convolution kernel.
        /// Computational Principle: x-direction derivative template of Scharr operator for vertical edge detection,
        /// offering better rotational symmetry than Sobel operator.
        /// Mathematical Form: G_x = [-3, 0, 3; -10, 0, 10; -3, 0, 3] * I.
        /// Physical Significance: Computes intensity change rate along x-direction, corresponding to vertical edge detection.
        /// </summary>
        private static readonly Mat Kx = Mat.FromPixelData(3, 3, MatType.CV_32F,
            new float[] { -3, 0, 3, -10, 0, 10, -3, 0, 3 });

        /// <summary>
        /// Scharr vertical gradient convolution kernel.
        /// Computational Principle: y-direction derivative template of Scharr operator for horizontal edge detection.
        /// Mathematical Form: G_y = [-3, -10, -3; 0, 0, 0; 3, 10, 3] * I.
        /// Physical Significance: Computes intensity change rate along y-direction, corresponding to horizontal edge detection.
        /// </summary>
        private static readonly Mat Ky = Mat.FromPixelData(3, 3, MatType.CV_32F,
            new float[] { -3, -10, -3, 0, 0, 0, 3, 10, 3 });

        /// <summary>
        /// Main function for single-scale X-ray image detail enhancement based on quantum tunneling effect.
        /// Computational Principle: Linearly maps 16-bit image to [0,1] interval,
        /// applies quantum tunneling enhancement algorithm, then remaps to 16-bit range.
        /// </summary>
        /// <param name="inputImage">Input 16-bit unsigned grayscale image.</param>
        /// <param name="enhanceFactor">Detail enhancement factor α (0 ≤ α ≤ 1).</param>
        /// <param name="beta1">First-order barrier weight coefficient β₁ (default 1.0).</param>
        /// <param name="beta2">Second-order barrier weight coefficient β₂ (default 1.0).</param>
        /// <returns>Enhanced 16-bit unsigned grayscale image.</returns>
        public static Mat SinglescaleEnhanceXRay16BitsGrayscaleImage(Mat inputImage, float enhanceFactor,
            float beta1 = 1.0f, float beta2 = 1.0f)
        {
            if (inputImage.Empty() || inputImage.Depth() != MatType.CV_16U)
                throw new ArgumentException("Input must be a 16-bit grayscale image");

            // Image normalization: I_norm = (I_orig - min) / (max - min)   (Eq. 5)
            Mat I_norm = new Mat();
            Cv2.Normalize(inputImage, I_norm, 0.0, 1.0, NormTypes.MinMax, MatType.CV_32F);

            // Compute normalized gradient matrices (first- and second-order)
            Mat[] gradientMatrices = ComputeGradientMatrices(I_norm);

            // Apply quantum tunneling enhancement
            Mat enhancedField = ApplyQuantumTunneling(
                I_norm,
                gradientMatrices[0], // G_xnorm
                gradientMatrices[1], // G_ynorm
                gradientMatrices[2], // G_xxnorm
                gradientMatrices[3], // G_yynorm
                gradientMatrices[4], // G_xynorm
                enhanceFactor,
                beta1,
                beta2);

            // Denormalization: map [0,1] back to [0,65535]
            Mat output = new Mat();
            Cv2.Normalize(enhancedField, output, 0.0, ushort.MaxValue, NormTypes.MinMax, MatType.CV_16U);

            foreach (var m in gradientMatrices) m.Dispose();
            I_norm.Dispose();
            enhancedField.Dispose();

            return output;
        }

        /// <summary>
        /// Multiscale quantum tunneling enhancement algorithm.
        /// Applies enhancement at different scales and fuses the results via hierarchical weighted differences.
        /// </summary>
        /// <param name="originalImage">Input 16-bit unsigned grayscale image.</param>
        /// <param name="scaleCount">Total number of scales N (N ≥ 1).</param>
        /// <param name="beta1">First-order barrier weight coefficient β₁ (default 1.0).</param>
        /// <param name="beta2">Second-order barrier weight coefficient β₂ (default 1.0).</param>
        /// <returns>Enhanced 16-bit unsigned grayscale image.</returns>
        public static Mat MultiscaleEnhanceXRay16BitsGrayscaleImage(Mat originalImage, int scaleCount,
            float beta1 = 1.0f, float beta2 = 1.0f)
        {
            if (originalImage.Empty() || originalImage.Depth() != MatType.CV_16U)
                throw new ArgumentException("Input must be a 16-bit grayscale image");

            Mat I_norm = new Mat();
            Cv2.Normalize(originalImage, I_norm, 0.0, 1.0, NormTypes.MinMax, MatType.CV_32F);

            Mat accumulativeField = Mat.Zeros(I_norm.Size(), I_norm.Type());
            Mat currentScaleField = null;

            Mat[] gradientMatrices = ComputeGradientMatrices(I_norm);

            for (int scaleIndex = 0; scaleIndex < scaleCount; scaleIndex++)
            {
                // Scale-dependent enhancement factor f_k = 1 - e^{-k}   (Eq. 35)
                float enhanceFactor = (float)(1.0 - Math.Exp(-(scaleIndex + 1)));

                Mat enhancedField = ApplyQuantumTunneling(
                    I_norm,
                    gradientMatrices[0],
                    gradientMatrices[1],
                    gradientMatrices[2],
                    gradientMatrices[3],
                    gradientMatrices[4],
                    enhanceFactor,
                    beta1,
                    beta2);

                // Multiscale fusion: A_k = A_{k-1} + Δ_k / w_k   (Eqs. 37-39)
                accumulativeField += (currentScaleField == null
                    ? (I_norm - enhancedField)
                    : (currentScaleField - enhancedField)) * 1.0f / (float)(scaleCount - scaleIndex);

                if (currentScaleField != null) currentScaleField.Dispose();
                currentScaleField = enhancedField;
            }

            foreach (var m in gradientMatrices) m.Dispose();

            // Final field superposition: E_multiscale = A_N + E_N   (Eq. 40)
            if (currentScaleField != null)
            {
                accumulativeField += currentScaleField;
                currentScaleField.Dispose();
            }

            Mat output = new Mat();
            Cv2.Normalize(accumulativeField, output, 0.0, ushort.MaxValue, NormTypes.MinMax, MatType.CV_16U);

            I_norm.Dispose();
            accumulativeField.Dispose();

            return output;
        }

        /// <summary>
        /// Applies quantum tunneling enhancement pixel-wise.
        /// For each normalized pixel, computes tunneling probability and then applies
        /// the enhancement formula E = I + α (I - I·P)  (Eq. 33).
        /// </summary>
        private static unsafe Mat ApplyQuantumTunneling(
            Mat I_norm, Mat G_xnorm, Mat G_ynorm, Mat G_xxnorm, Mat G_yynorm, Mat G_xynorm,
            float enhanceFactor, float beta1, float beta2)
        {
            Mat result = I_norm.Clone();
            int rows = I_norm.Rows;
            int cols = I_norm.Cols;

            float* quantumPtr = (float*)I_norm.Data.ToPointer();
            float* resultPtr = (float*)result.Data.ToPointer();

            float*[] gradPtrs = new float*[5];
            gradPtrs[0] = (float*)G_xnorm.Data.ToPointer();
            gradPtrs[1] = (float*)G_ynorm.Data.ToPointer();
            gradPtrs[2] = (float*)G_xxnorm.Data.ToPointer();
            gradPtrs[3] = (float*)G_yynorm.Data.ToPointer();
            gradPtrs[4] = (float*)G_xynorm.Data.ToPointer();

            long quantumStep = I_norm.Step() / sizeof(float);
            long resultStep = result.Step() / sizeof(float);
            long[] gradSteps = new long[5];
            for (int k = 0; k < 5; k++)
                gradSteps[k] = G_xnorm.Step() / sizeof(float);  // all gradient mats have same step

            Parallel.For(0, rows, i =>
            {
                long qRowOff = i * quantumStep;
                long rRowOff = i * resultStep;
                long[] gRowOff = new long[5];
                for (int k = 0; k < 5; k++) gRowOff[k] = i * gradSteps[k];

                for (int j = 0; j < cols; j++)
                {
                    float p_norm = quantumPtr[qRowOff + j];
                    float d_xnorm = gradPtrs[0][gRowOff[0] + j];
                    float d_ynorm = gradPtrs[1][gRowOff[1] + j];
                    float d_xxnorm = gradPtrs[2][gRowOff[2] + j];
                    float d_yynorm = gradPtrs[3][gRowOff[3] + j];
                    float d_xynorm = gradPtrs[4][gRowOff[4] + j];

                    // Compute quantum tunneling probability (Eq. 29)
                    float tunnelProb = ComputeTunnelProbability(
                        p_norm, d_xnorm, d_ynorm, d_xxnorm, d_yynorm, d_xynorm,
                        enhanceFactor, beta1, beta2);

                    // Apply enhancement: E = I + α (I - I·P)  (Eq. 33)
                    float enhanced = p_norm + enhanceFactor * (p_norm - p_norm * tunnelProb);

                    resultPtr[rRowOff + j] = Math.Max(0, Math.Min(1, enhanced));
                }
            });

            return result;
        }

        /// <summary>
        /// Computes five normalized gradient matrices:
        /// [G_xnorm, G_ynorm, G_xxnorm, G_yynorm, G_xynorm].
        /// First-order gradients via Scharr operator, second-order via repeated convolution.
        /// All matrices are min-max normalized to [0,1].
        /// </summary>
        private static Mat[] ComputeGradientMatrices(Mat I_norm)
        {
            Mat[] grad = new Mat[5];

            // G_x = Kx * I_norm   (Eq. 6)
            Cv2.Filter2D(I_norm, grad[0] = new Mat(), MatType.CV_32F, Kx);
            // G_y = Ky * I_norm   (Eq. 7)
            Cv2.Filter2D(I_norm, grad[1] = new Mat(), MatType.CV_32F, Ky);
            // G_xx = Kx * G_x     (Eq. 10)
            Cv2.Filter2D(grad[0], grad[2] = new Mat(), MatType.CV_32F, Kx);
            // G_yy = Ky * G_y     (Eq. 11)
            Cv2.Filter2D(grad[1], grad[3] = new Mat(), MatType.CV_32F, Ky);
            // G_xy = Ky * G_x     (Eq. 12)
            Cv2.Filter2D(grad[0], grad[4] = new Mat(), MatType.CV_32F, Ky);

            // Min-max normalization to [0,1] for each gradient matrix (Eqs. 13-17)
            for (int i = 0; i < 5; i++)
                Cv2.Normalize(grad[i], grad[i], 0, 1, NormTypes.MinMax);

            return grad;
        }

        /// <summary>
        /// Computes the normalized quantum potential q_norm for a single pixel.
        /// Based on Madelung transformation and Hessian eigenvalue analysis (Eqs. 18-28).
        /// </summary>
        private static float ComputePotentialEnergy(float p_norm,
            float d_xnorm, float d_ynorm, float d_xxnorm, float d_yynorm, float d_xynorm)
        {
            // Probability density with numerical stability (Eq. 18)
            float rho = Math.Max(p_norm, 1e-8f);

            // Core quantum potential (Eqs. 19-21)
            float laplacian = d_xxnorm + d_yynorm;                          // ∇²ρ
            float gradientSquared = d_xnorm * d_xnorm + d_ynorm * d_ynorm;  // |∇ρ|²
            float q_core = -(0.5f * laplacian / rho - 0.25f * gradientSquared / (rho * rho));

            // Hessian eigenvalues (Eqs. 22-25)
            float traceH = d_xxnorm + d_yynorm;
            float detH = d_xxnorm * d_yynorm - d_xynorm * d_xynorm;
            float discriminant = Math.Max(0, traceH * traceH - 4 * detH);
            float lambda1 = (traceH + (float)Math.Sqrt(discriminant)) / 2;
            float lambda2 = (traceH - (float)Math.Sqrt(discriminant)) / 2;

            // Curvature anisotropy (Eq. 26) with ε = 1e-8
            float curvatureSum = Math.Abs(lambda1) + Math.Abs(lambda2) + 1e-8f;
            float c_anisotropy = Math.Abs(lambda1 - lambda2) / curvatureSum;

            // Comprehensive quantum potential (Eq. 27)
            float q_comprehensive = Math.Abs(q_core + c_anisotropy);

            // Adaptive normalization (Eq. 28)
            return q_comprehensive / (q_comprehensive + 1e-8f);
        }

        /// <summary>
        /// Computes quantum tunneling probability for a single normalized pixel.
        /// Formula: p_pixel = exp( α ( q_norm - β₁·G₁ - β₂·G₂ ) )   (Eq. 29-31).
        /// </summary>
        /// <param name="p_norm">Normalized pixel intensity.</param>
        /// <param name="d_xnorm">Normalized first-order x-gradient.</param>
        /// <param name="d_ynorm">Normalized first-order y-gradient.</param>
        /// <param name="d_xxnorm">Normalized second-order xx-gradient.</param>
        /// <param name="d_yynorm">Normalized second-order yy-gradient.</param>
        /// <param name="d_xynorm">Normalized second-order xy-gradient.</param>
        /// <param name="enhanceFactor">Enhancement factor α.</param>
        /// <param name="beta1">Weight coefficient for first-order barrier β₁.</param>
        /// <param name="beta2">Weight coefficient for second-order barrier β₂.</param>
        /// <returns>Tunneling probability in [0,1].</returns>
        private static float ComputeTunnelProbability(float p_norm,
            float d_xnorm, float d_ynorm, float d_xxnorm, float d_yynorm, float d_xynorm,
            float enhanceFactor, float beta1, float beta2)
        {
            // Quantum potential q_norm (Eqs. 18-28)
            float q_norm = ComputePotentialEnergy(p_norm, d_xnorm, d_ynorm, d_xxnorm, d_yynorm, d_xynorm);

            // First-order barrier G₁ (Eq. 30)
            float G1 = (float)Math.Sqrt(d_xnorm * d_xnorm + d_ynorm * d_ynorm);

            // Second-order barrier G₂ (Eq. 31)
            float G2 = (float)Math.Sqrt(d_xxnorm * d_xxnorm + d_yynorm * d_yynorm + 2 * d_xynorm * d_xynorm);

            // Tunneling probability (Eq. 29)
            float tunnelProb = (float)Math.Exp(enhanceFactor * (q_norm - beta1 * G1 - beta2 * G2));

            return Math.Max(0, Math.Min(1, tunnelProb));
        }

        /// <summary>
        /// Entry point for DICOM image single-scale quantum field enhancement.
        /// Converts DICOM pixel data to OpenCV matrix, applies positive inversion,
        /// runs single-scale enhancement, and rebuilds a DICOM dataset.
        /// </summary>
        public static (Mat unenhanced, Mat enhanced, DicomImage dicomOut)
            EnhanceBySinglescaleQuantumFieldRenormalization(this DicomImage dicomImage,
                float enhanceFactor = 0.5f, float beta1 = 1.0f, float beta2 = 1.0f)
        {
            var pixelData = PixelDataFactory.Create(dicomImage.PixelData, 0).Rescale(dicomImage.Scale);
            if (pixelData is not GrayscalePixelDataU16 dicomPixels)
                return (new Mat(), new Mat(), default);

            int width = dicomImage.Width, height = dicomImage.Height;
            Mat unenhanced = Mat.FromPixelData(height, width, MatType.CV_16UC1, dicomPixels.Data);

            // Positive inversion: I_pos = 65535 - I_neg
            unsafe
            {
                ushort* ptr = (ushort*)unenhanced.Data;
                Parallel.For(0, height, y =>
                {
                    int rowStart = y * width;
                    for (int x = 0; x < width; x++)
                        ptr[rowStart + x] = (ushort)(ushort.MaxValue - ptr[rowStart + x]);
                });
            }

            Mat enhanced = SinglescaleEnhanceXRay16BitsGrayscaleImage(unenhanced, enhanceFactor, beta1, beta2);

            using (var pinned = new PinnedByteArray(enhanced.Cols * enhanced.Rows * sizeof(ushort)))
            {
                Marshal.Copy(enhanced.Data, pinned.Data, 0, pinned.Count);

                var dataset = new DicomDataset();
                dataset.Add(DicomTag.PhotometricInterpretation, PhotometricInterpretation.Monochrome2.Value);
                dataset.Add(DicomTag.Rows, (ushort)enhanced.Rows);
                dataset.Add(DicomTag.Columns, (ushort)enhanced.Cols);
                dataset.Add(DicomTag.BitsAllocated, (ushort)16);
                dataset.Add(DicomTag.SOPClassUID, "1.2.840.10008.5.1.4.1.1.2");
                dataset.Add(DicomTag.SOPInstanceUID, "1.2.840.10008.5.1.4.1.1.2.20181120090837121314");

                var pixelDataOut = DicomPixelData.Create(dataset, true);
                pixelDataOut.BitsStored = 16;
                pixelDataOut.SamplesPerPixel = 1;
                pixelDataOut.HighBit = 15;
                pixelDataOut.PixelRepresentation = 0;
                pixelDataOut.PlanarConfiguration = 0;
                pixelDataOut.AddFrame(new MemoryByteBuffer(pinned.Data));

                if (dataset.GetDicomItem<DicomItem>(DicomTag.PixelData) != null)
                    return (unenhanced, enhanced, new DicomImage(dataset));
                else
                    return (unenhanced, enhanced, default);
            }
        }

        /// <summary>
        /// Entry point for DICOM image multiscale quantum field enhancement.
        /// Converts DICOM pixel data, applies positive inversion, runs multiscale enhancement,
        /// and rebuilds the DICOM dataset.
        /// </summary>
        public static (Mat unenhanced, Mat enhanced, DicomImage dicomOut)
            EnhanceByMultiscaleQuantumFieldRenormalization(this DicomImage dicomImage,
                int scaleCount = 5, float beta1 = 1.0f, float beta2 = 1.0f)
        {
            var pixelData = PixelDataFactory.Create(dicomImage.PixelData, 0).Rescale(dicomImage.Scale);
            if (pixelData is not GrayscalePixelDataU16 dicomPixels)
                return (new Mat(), new Mat(), default);

            int width = dicomImage.Width, height = dicomImage.Height;
            Mat unenhanced = Mat.FromPixelData(height, width, MatType.CV_16UC1, dicomPixels.Data);

            // Positive inversion
            unsafe
            {
                ushort* ptr = (ushort*)unenhanced.Data;
                Parallel.For(0, height, y =>
                {
                    int rowStart = y * width;
                    for (int x = 0; x < width; x++)
                        ptr[rowStart + x] = (ushort)(ushort.MaxValue - ptr[rowStart + x]);
                });
            }

            Mat enhanced = MultiscaleEnhanceXRay16BitsGrayscaleImage(unenhanced, scaleCount, beta1, beta2);

            using (var pinned = new PinnedByteArray(enhanced.Cols * enhanced.Rows * sizeof(ushort)))
            {
                Marshal.Copy(enhanced.Data, pinned.Data, 0, pinned.Count);

                var dataset = new DicomDataset();
                dataset.Add(DicomTag.PhotometricInterpretation, PhotometricInterpretation.Monochrome2.Value);
                dataset.Add(DicomTag.Rows, (ushort)enhanced.Rows);
                dataset.Add(DicomTag.Columns, (ushort)enhanced.Cols);
                dataset.Add(DicomTag.BitsAllocated, (ushort)16);
                dataset.Add(DicomTag.SOPClassUID, "1.2.840.10008.5.1.4.1.1.2");
                dataset.Add(DicomTag.SOPInstanceUID, "1.2.840.10008.5.1.4.1.1.2.20181120090837121314");

                var pixelDataOut = DicomPixelData.Create(dataset, true);
                pixelDataOut.BitsStored = 16;
                pixelDataOut.SamplesPerPixel = 1;
                pixelDataOut.HighBit = 15;
                pixelDataOut.PixelRepresentation = 0;
                pixelDataOut.PlanarConfiguration = 0;
                pixelDataOut.AddFrame(new MemoryByteBuffer(pinned.Data));

                if (dataset.GetDicomItem<DicomItem>(DicomTag.PixelData) != null)
                    return (unenhanced, enhanced, new DicomImage(dataset));
                else
                    return (unenhanced, enhanced, default);
            }
        }
    }
}