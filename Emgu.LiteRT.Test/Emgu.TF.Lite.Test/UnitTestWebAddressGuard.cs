// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System;
using System.Net;
using System.Threading.Tasks;
using Emgu.LiteRT.LM.Agents;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// read_web_page reads an address the model chose: it must refuse the device's own and the local network's addresses.
[TestFixture]
public class UnitTestWebAddressGuard
{
    [TestCase("8.8.8.8")]
    [TestCase("1.1.1.1")]
    [TestCase("172.15.255.255")]
    [TestCase("172.32.0.1")]
    [TestCase("100.63.255.255")]
    [TestCase("2606:4700:4700::1111")]
    public void PublicAddressesAreAllowed(string address)
    {
        Assert.That(WebAddressGuard.IsPublic(IPAddress.Parse(address)), Is.True);
    }

    [TestCase("127.0.0.1")]
    [TestCase("127.1.2.3")]
    [TestCase("10.0.0.5")]
    [TestCase("172.16.0.1")]
    [TestCase("172.31.255.255")]
    [TestCase("192.168.1.1")]
    [TestCase("169.254.169.254")]
    [TestCase("100.64.0.1")]
    [TestCase("0.0.0.0")]
    [TestCase("224.0.0.1")]
    [TestCase("255.255.255.255")]
    [TestCase("::1")]
    [TestCase("::")]
    [TestCase("fe80::1")]
    [TestCase("fc00::1")]
    [TestCase("fd12:3456::1")]
    [TestCase("ff02::1")]
    [TestCase("::ffff:127.0.0.1")]
    [TestCase("::ffff:192.168.0.1")]
    public void LocalAddressesAreRefused(string address)
    {
        Assert.That(WebAddressGuard.IsPublic(IPAddress.Parse(address)), Is.False);
    }

    [Test]
    public async Task AddressesGivenAsDigitsAreCheckedWithoutALookup()
    {
        Assert.That(await WebAddressGuard.IsPublicAsync(new Uri("http://127.0.0.1:8080/x")), Is.False);
        Assert.That(await WebAddressGuard.IsPublicAsync(new Uri("http://169.254.169.254/latest/meta-data/")), Is.False);
        Assert.That(await WebAddressGuard.IsPublicAsync(new Uri("http://[::1]/")), Is.False);
        Assert.That(await WebAddressGuard.IsPublicAsync(new Uri("http://93.184.216.34/")), Is.True);
    }

    [Test]
    public async Task LocalhostIsRefused()
    {
        Assert.That(await WebAddressGuard.IsPublicAsync(new Uri("http://localhost/")), Is.False);
    }

    [Test]
    public void NoAddressIsNotPublic()
    {
        Assert.That(WebAddressGuard.IsPublic(null), Is.False);
    }

    [TestCase("http://192.168.1.20:8080/v1", true)]
    [TestCase("http://myserver.local:1234/v1", true)]
    [TestCase("http://example.com/v1", true)]
    [TestCase("https://example.com/v1", false)]
    [TestCase("http://localhost:1234/v1", false)]
    [TestCase("http://LOCALHOST/v1", false)]
    [TestCase("http://127.0.0.1:1234/v1", false)]
    [TestCase("http://[::1]:1234/v1", false)]
    [TestCase("not a url", false)]
    [TestCase("", false)]
    public void CleartextToAnotherDevice(string url, bool expected)
    {
        Assert.That(WebAddressGuard.IsCleartextToAnotherDevice(url), Is.EqualTo(expected));
    }
}
