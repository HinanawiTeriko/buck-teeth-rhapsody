using Godot;

namespace Nago.Audio;

/// <summary>只改变播放器自己的资源副本，保留源文件与剧情一次性音频的循环设置。</summary>
internal static class LoopingAudio
{
    public static AudioStream? Prepare(AudioStream? stream) => stream switch
    {
        AudioStreamOggVorbis ogg => WithLoop((AudioStreamOggVorbis)ogg.Duplicate()),
        AudioStreamMP3 mp3 => WithLoop((AudioStreamMP3)mp3.Duplicate()),
        _ => stream,
    };

    private static AudioStreamOggVorbis WithLoop(AudioStreamOggVorbis stream) { stream.Loop = true; return stream; }
    private static AudioStreamMP3 WithLoop(AudioStreamMP3 stream) { stream.Loop = true; return stream; }

    public static void Release(AudioStreamPlayer player)
    {
        player.Stop();
        AudioStream? stream = player.Stream;
        player.Stream = null;
        ReleaseCopy(stream);
    }

    public static void Release(AudioStreamPlayer2D player)
    {
        player.Stop();
        AudioStream? stream = player.Stream;
        player.Stream = null;
        ReleaseCopy(stream);
    }

    // Ogg／MP3 在 Prepare 中明确复制并由此播放器独占。提前释放可避免退出时等待 C# GC 的资源引用。
    private static void ReleaseCopy(AudioStream? stream)
    {
        if (stream is AudioStreamOggVorbis or AudioStreamMP3) stream.Dispose();
    }
}
