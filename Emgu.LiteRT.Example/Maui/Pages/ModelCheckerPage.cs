//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System.Text;
using Emgu.TF.Lite;
using Emgu.LiteRT.LM.Maui;

namespace Maui.Demo.Lite;

public class ModelCheckerPage : ContentPage
{
    private readonly Label _fileLabel;
    private readonly Label _infoLabel;

    public ModelCheckerPage()
    {
        Shell.SetNavBarIsVisible(this, false);
        BackgroundColor = Theme.PageBackground;

        Button pick = Theme.PrimaryButton("Choose Model File", Theme.GlyphText);
        pick.Clicked += OnButtonClicked;

        _fileLabel = new Label
        {
            Text = "No model selected",
            FontFamily = Theme.TitleFont,
            FontSize = 15,
            TextColor = Theme.PrimaryText,
            LineBreakMode = LineBreakMode.MiddleTruncation
        };
        _infoLabel = new Label
        {
            Text = "Please select a .tflite file to see the model parameters.",
            FontFamily = Theme.BodyFont,
            FontSize = 14,
            TextColor = Theme.SecondaryText
        };

        var infoStack = new VerticalStackLayout
        {
            Spacing = 12,
            Children =
            {
                Theme.SectionTitle("Model Details"),
                _fileLabel,
                Theme.Divider(),
                _infoLabel
            }
        };

        var content = new VerticalStackLayout
        {
            Spacing = 16,
            Padding = new Thickness(16, 12, 16, 24),
            Children =
            {
                Theme.PageHeader(this, Theme.GlyphSettings, "Model Checker", "Inspect the inputs and outputs of a .tflite model.", tag: MainPage.Describe("Model Checker").Tag, category: MainPage.Describe("Model Checker").Category),
                pick,
                Theme.Card(infoStack),
                Theme.AboutCard("Loads a TensorFlow Lite model file with the interpreter, allocates its tensors and lists the input and output tensors together with the number of tensors and operations in the model.")
            }
        };
        Content = Theme.CenteredScroll(content);
    }

    private static String IntArrayToString(int[] values)
    {
        return String.Format("[{0}]", String.Join(",", values));
    }

    private static String GetModelInfo(String fileName)
    {
        StringBuilder modelResult = new StringBuilder();
        try
        {
            modelResult.Append(String.Format("File Name:{0}{1}", fileName, Environment.NewLine));
            modelResult.Append(Environment.NewLine);

            using (FlatBufferModel fbm = new FlatBufferModel(fileName))
            {
                if (!fbm.CheckModelIdentifier())
                    throw new Exception("Model identifier check failed");

                using (Interpreter interpreter = new Interpreter(fbm))
                {
                    interpreter.SetNumThreads(CpuThreadSettings.Count);

                    Status allocateTensorStatus = interpreter.AllocateTensors();
                    if (allocateTensorStatus == Status.Error)
                        throw new Exception("Failed to allocate tensor");
                    int[] input = interpreter.InputIndices;
                    for (int i = 0; i < input.Length; i++)
                    {
                        Tensor inputTensor = interpreter.GetTensor(input[i]);

                        modelResult.Append(String.Format("Input {0} ({1}): {2}{3}{4}", i, inputTensor.Name,
                            inputTensor.Type, IntArrayToString( inputTensor.Dims ), Environment.NewLine));
                    }

                    modelResult.Append(Environment.NewLine);

                    int[] output = interpreter.OutputIndices;
                    for (int i = 0; i < output.Length; i++)
                    {
                        Tensor outputTensor = interpreter.GetTensor(output[i]);

                        modelResult.Append(String.Format("Output {0} ({1}): {2}{3}{4}", i, outputTensor.Name,
                            outputTensor.Type, IntArrayToString( outputTensor.Dims ), Environment.NewLine));
                    }

                    modelResult.Append(Environment.NewLine);

                    modelResult.Append(String.Format(
                        "Tensor size (number of tensors in the model): {0}{1}",
                        interpreter.TensorSize,
                        Environment.NewLine));
                    modelResult.Append(String.Format(
                        "Node size (number of ops in the model): {0}{1}",
                        interpreter.NodeSize,
                        Environment.NewLine));

                }
            }

            return modelResult.ToString();
        }
        catch (Exception ex)
        {
            modelResult.Append(String.Format("The file could not be read as a TF Lite model: {0}{1}", ex.Message,
                Environment.NewLine));
            return modelResult.ToString();
        }
    }

    private async void OnButtonClicked(Object sender, EventArgs args)
    {
        // One model at a time: a second pick while the first is read would be overwritten by the slower one.
        Button pick = (Button)sender;
        pick.IsEnabled = false;
        try
        {
            FileResult fileResult = await FilePicker.PickAsync(PickOptions.Default);
            if (fileResult == null) //canceled
                return;
            String fileName = fileResult.FullPath;

            _fileLabel.Text = System.IO.Path.GetFileName(fileName);
            _infoLabel.TextColor = Theme.PrimaryText;
            _infoLabel.Text = "Reading model...";
            _infoLabel.Text = await Task.Run(() => GetModelInfo(fileName));
        }
        catch (Exception ex)
        {
            _infoLabel.TextColor = Theme.Danger;
            _infoLabel.Text = "The file could not be opened: " + ex.Message;
        }
        finally
        {
            pick.IsEnabled = true;
        }
    }
}
