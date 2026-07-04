using NAudio.Dsp;
using NAudio.Wave;
using System.Net.Sockets;

namespace LED_DDP_DRIVER_CONSOLE
{
    internal class Program
    {
        const string OpenBekenIp = "192.168.31.238";
        const int DdpPort = 4048;

        const int FftLength = 1024;
        static float[] sampleBuffer = new float[FftLength];
        static int bufferIndex = 0;

        static double currentRed = 0;
        static double currentBlue = 0;

        static UdpClient udpClient = new UdpClient();

        static void Main(string[] args)
        {
            Console.WriteLine("Uruchamianie bezpośredniego nasłuchu WASAPI");

            var capture = new WasapiLoopbackCapture();
            capture.DataAvailable += OnDataAvailable;
            capture.RecordingStopped += (s, a) => capture.Dispose();

            capture.StartRecording();

            Console.WriteLine($"Nasłuch aktywny (Format: {capture.WaveFormat}). Naciśnij Enter, aby zakończyć.");
            Console.ReadLine();

            capture.StopRecording();
        }
        static void OnDataAvailable(object sender, WaveInEventArgs e)
        {
            var capture = (WasapiLoopbackCapture)sender;
            int bytesPerSample = capture.WaveFormat.BitsPerSample / 8;
            int channels = capture.WaveFormat.Channels;

            for (int i = 0; i < e.BytesRecorded; i += bytesPerSample * channels)
            {
                float sampleLeft = BitConverter.ToSingle(e.Buffer, i);
                float sampleRight = channels > 1 ? BitConverter.ToSingle(e.Buffer, i + bytesPerSample) : sampleLeft;

                float monoSample = (sampleLeft + sampleRight) / 2f;

                sampleBuffer[bufferIndex++] = monoSample;

                if (bufferIndex >= FftLength)
                {
                    ProcessFftAndSendDdp(capture.WaveFormat.SampleRate);
                    bufferIndex = 0;
                }
            }
        }
        static void ProcessFftAndSendDdp(int sampleRate)
        {
            Complex[] fftBuffer = new Complex[FftLength];
            for (int i = 0; i < FftLength; i++)
            {
                double window = FastFourierTransform.HannWindow(i, FftLength);
                fftBuffer[i].X = (float)(sampleBuffer[i] * window);
                fftBuffer[i].Y = 0;
            }

            FastFourierTransform.FFT(true, (int)Math.Log(FftLength, 2), fftBuffer);

            float hzPerBin = (float)sampleRate / FftLength;

            double bassEnergy = 0;
            double highEnergy = 0;

            for (int i = 1; i < FftLength / 2; i++)
            {
                float hz = i * hzPerBin;
                double magnitude = Math.Sqrt(fftBuffer[i].X * fftBuffer[i].X + fftBuffer[i].Y * fftBuffer[i].Y);

                if (hz >= 20 && hz <= 250) bassEnergy += magnitude;
                if (hz >= 4000 && hz <= 15000) highEnergy += magnitude;
            }

            double bassThreshold = 0.3;
            double bassGain = 8.0;

            double highThreshold = 0.15;
            double highGain = 6.0;

            double targetRed = 0;
            double targetBlue = 0;

            if (bassEnergy > bassThreshold)
            {
                targetRed = (bassEnergy - bassThreshold) * bassGain * 255;
            }

            if (highEnergy > highThreshold)
            {
                targetBlue = (highEnergy - highThreshold) * highGain * 255;
            }

            if (targetRed > currentRed) currentRed = targetRed;
            else currentRed *= 0.85;

            if (targetBlue > currentBlue) currentBlue = targetBlue;
            else currentBlue *= 0.85;

            byte red = (byte)Math.Min(255, Math.Max(0, currentRed));
            byte blue = (byte)Math.Min(255, Math.Max(0, currentBlue));
            byte green = 0;

            if (blue > red + 20)
            {
                red = (byte)(blue * 0.5);
                green = 0;
            }

            Console.WriteLine("RED: "+ red+ " | GREEN: " + green + " | BLUE: " + blue);
            SendDdpPacket(red, green, blue);
        }

        static void SendDdpPacket(byte r, byte g, byte b)
        {
            byte[] ddpPacket = new byte[13];

            ddpPacket[0] = 0x41;
            ddpPacket[1] = 0x00;
            ddpPacket[2] = 0x01;
            ddpPacket[3] = 0x01;
            ddpPacket[4] = 0x00;
            ddpPacket[5] = 0x00;
            ddpPacket[6] = 0x00;
            ddpPacket[7] = 0x00;
            ddpPacket[8] = 0x00;
            ddpPacket[9] = 0x03;

            ddpPacket[10] = r;
            ddpPacket[11] = g;
            ddpPacket[12] = b;

            try
            {
                udpClient.Send(ddpPacket, ddpPacket.Length, OpenBekenIp, DdpPort);
            }
            catch
            {
            }
        }
    }
}
