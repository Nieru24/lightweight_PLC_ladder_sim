using LadderSim;
using Xunit;

namespace LadderSim.Tests;

public class TimingTests
{
    [Fact]
    public void Recorder_StoresChanges_AndForgetsAfterThirtySeconds()
    {
        var project = new Project();
        var input = new Tag { Name = "IN", Type = TagType.Input };
        project.Tags.Add(new Tag { Name = "OUT", Type = TagType.Output });
        project.Tags.Add(input);
        project.Tags.Add(new Tag { Name = "M", Type = TagType.Memory });
        var recorder = new TimingRecorder();

        recorder.Record(project, 50);
        recorder.Record(project, 50); // no change, nothing new stored
        input.Value = true;
        recorder.Record(project, 50);
        Assert.Equal("IN,OUT", string.Join(",", recorder.Names));
        Assert.Equal(2, recorder.Samples.Count);

        recorder.Record(project, TimingRecorder.WindowMs + 1000);
        Assert.Equal(1, recorder.Samples.Count);
        Assert.True(recorder.Samples[0].Values[0]);
    }
}
